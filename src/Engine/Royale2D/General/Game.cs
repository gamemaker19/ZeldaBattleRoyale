using SFML.Graphics;
using SFML.System;
using SFML.Window;
using Shared;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using KeyEventArgs = SFML.Window.KeyEventArgs;
using JoystickButtonEventArgs = SFML.Window.JoystickButtonEventArgs;
using JoystickMoveEventArgs = SFML.Window.JoystickMoveEventArgs;
using View = SFML.Graphics.View;

namespace Royale2D
{
    public static class Game
    {
        public static RenderWindow window = null!;

        public static Drawer menuDrawer = null!;
        public static Drawer worldDrawer = null!;
        public static Drawer hudDrawer = null!;
        public static Drawer debugDrawer = null!;

        public static GlobalInputState input = new GlobalInputState();

        // Menus and the big map screens are laid out for this width and drawn centered in a wider screen,
        // and gameplay/bot ranges measured in screens use it so a wider screen doesn't change gameplay
        public const int ClassicScreenW = 256;
        public const int HalfClassicScreenW = ClassicScreenW / 2;
        // 21:9 at the classic height
        public const int MaxScreenW = 522;

        // The HUD canvas, as wide as the window's aspect allows when the HUD xml's root is 100% wide, or in matches that allow custom aspects.
        // The world only fills it in the latter, see Camera.canvasW
        public static int ScreenW { get; private set; } = ClassicScreenW;
        public const int ScreenH = 224;
        public static int HalfScreenW => ScreenW / 2;
        public const int HalfScreenH = ScreenH / 2;
        public static int ClassicOffsetX => (ScreenW - ClassicScreenW) / 2;

        // When on, drawers render straight onto the window at its native resolution instead of a fixed size texture
        public static bool highFidelity => Options.main.highFidelity;

        // A zoomed out world's pixels are smaller than a screen pixel, so it needs high fidelity and a window big enough to show them
        public static bool CanZoomOut() => Options.main.highFidelity && (isFullScreen || windowScale > 1);

        public static bool CanUseWidescreen() => Options.main.highFidelity;

        public static uint windowW => window.Size.X;
        public static uint windowH => window.Size.Y;
        // Capped to what fits the screen, without changing the saved option, so a bigger screen later gets the player's choice back
        public static uint windowScale => Math.Min(Options.main.GetWindowScale(), maxWindowScale);

        // The largest window scale that fits on the main screen. Set once at startup
        public static uint maxWindowScale { get; private set; } = (uint)Options.WindowScaleOptions.Count;

        // Room for the title bar and taskbar
        const int WindowScreenMargin = 80;

        static uint GetMaxWindowScale()
        {
            int fitW = ((int)VideoMode.DesktopMode.Width - WindowScreenMargin) / ClassicScreenW;
            int fitH = ((int)VideoMode.DesktopMode.Height - WindowScreenMargin) / ScreenH;
            return (uint)Math.Clamp(Math.Min(fitW, fitH), 1, Options.WindowScaleOptions.Count);
        }

        // All 4 drawers composite onto this one native-resolution texture, which then gets scaled to fit the window in a single draw
        static RenderTexture screenTexture = null!;
        static readonly SFML.Graphics.Sprite drawerSprite = new();
        static readonly SFML.Graphics.Sprite screenSprite = new();

        // Only use these 4 values below for rendering code. Not netcode safe
        public const float spfConst = 1 / 60f;
        public static float spf;
        public static float fps;
        public static double time;

        // FPS text for the Show FPS option, averaged over short windows so it's readable instead of changing every frame
        const float FpsTextWindowSeconds = 0.25f;
        public static readonly StringBuilder fpsText = new();
        static int fpsWindowFrames;
        static float fpsWindowSeconds;
        static int fpsWindowSimSteps;
        // Shown in the FPS text's corner for a few seconds after a screenshot, replacing the FPS text if it's on
        const double ScreenshotStatusSeconds = 3;
        static readonly StringBuilder screenshotStatusText = new();
        static double screenshotStatusEndTime;
        // Sim steps run by the last completed frame, the same frame spf measures
        static int lastFrameSimSteps = 1;

        // SFML's limiter waits a frame from when the last one ended, so each oversleep adds up (~57 FPS at a 60 limit on macOS).
        // WaitForPacedFrame paces frames on a fixed timeline instead. 0 when vsync paces alone
        static int pacedFps;
        static long nextPacedFrameTimestamp;
        static readonly long pacingSpinTicks = Stopwatch.Frequency * 2 / 1000;

        // While fast forwarding, sim steps run back to back for this long, then one frame renders. Keeps the window drawing at ~60 FPS
        // while the sim runs as fast as the CPU allows, instead of paying for a render and present every step
        const int FastForwardSimBudgetMs = 15;
        static readonly long fastForwardSimBudgetTicks = Stopwatch.Frequency * FastForwardSimBudgetMs / 1000;

        // When the current sim step should be done by, so bots know how much of the frame is left (see BotUpdater). Each step gets an equal
        // share of the frame, minus the last render and a margin for the OS and render spikes. Waiting on vsync isn't counted
        public static long stepDeadlineTimestamp = long.MaxValue;
        const int FrameMarginMs = 2;
        static long lastRenderTicks;
        // With vsync on at 60 FPS, frames can queue up in the driver and it can wait for vsync inside any draw call. That wait
        // can't be told apart from the draw calls' own time, so then only the render's work outside them counts, and the margin has to cover the rest
        static long lastRenderWorkTicks;
        static long gpuSubmitStartTimestamp;
        static bool canVsyncBlockDraws;
        // Draws to the GPU made before gpuSubmitStartTimestamp, i.e. the minimap's own texture
        static long earlyGpuDrawTicks;
        static long earlyGpuDrawStartTimestamp;
        // Last frame's update + render time as a fraction of the frame, excluding the vsync wait. Over 1 means it ran late
        public static float lastFrameWorkFraction;

        public static int frameCount;

        // Set once at startup. When false no shaders are loaded and every shader lookup returns null
        public static bool shadersSupported;

        public static void Init()
        {
            MainThreadDispatcher.InstallOnCurrentThread();

            maxWindowScale = GetMaxWindowScale();
            if (Options.isFirstLaunch)
            {
                Options.main.windowScale = (int)maxWindowScale - 1;
            }

            shadersSupported = SFML.Graphics.Shader.IsAvailable;
            if (!shadersSupported)
            {
                Logger.LogRelease("Shaders are not supported on this system. Running without them");
            }
            Assets.Init();
            PolishData.Init();
            Damagers.Init();
            Items.Init();
            MainMenu mainMenu = new MainMenu();
            // Starts the main menu music even if a first launch prompt is shown on top
            Menu.ChangeMenu(mainMenu);
            Menu startMenu = Options.isFirstLaunch ? PlayerNameMenu.CreateForFirstLaunch(mainMenu) : mainMenu;
            startMenu = WrapInShaderNotice(startMenu);
            // Before the name entry, since that saves options and needs to know where
            if (!PathConstants.isGameOutputFolderChosen)
            {
                startMenu = new SaveLocationMenu(startMenu);
            }
            if (startMenu != mainMenu)
            {
                Menu.ChangeMenu(startMenu);
            }

            window = CreateWindow();
            ApplyLaunchWindowPosition();

            menuDrawer = new Drawer(ClassicScreenW, ScreenH);
            worldDrawer = new Drawer(ScreenW, ScreenH);
            hudDrawer = new Drawer(ScreenW, ScreenH);
            debugDrawer = new Drawer(ScreenW, ScreenH);

            screenTexture = new RenderTexture((uint)ScreenW, ScreenH);
        }

        // A compile failure is shown every launch, since turning shaders off or updating drivers can fix it. No support at all is shown only once
        static Menu WrapInShaderNotice(Menu nextMenu)
        {
            if (Assets.anyShaderFailedToCompile)
            {
                return CreateShadersFailedNotice(nextMenu);
            }

            if (!shadersSupported && !Options.main.shownNoShaderSupportNotice)
            {
                MessageMenu notice = CreateNoShaderSupportNotice(nextMenu);
                notice.onContinue = () =>
                {
                    Options.main.shownNoShaderSupportNotice = true;
                    Options.main.SaveToFile();
                };
                return notice;
            }

            return nextMenu;
        }

        public static MessageMenu CreateShadersFailedNotice(Menu nextMenu)
        {
            return new MessageMenu(nextMenu, "GRAPHICS", "Shaders failed to load",
                "A few effects, like mail colors, may look different or be missing. See the log file in the logs folder for details. Turning on Disable Shaders in Options > Graphics stops this message.");
        }

        public static MessageMenu CreateNoShaderSupportNotice(Menu nextMenu)
        {
            return new MessageMenu(nextMenu, "GRAPHICS", "Shaders not supported",
                "Your graphics card doesn't support shaders, so the game runs without them. A few effects, like mail colors, look different or are missing.");
        }

        // SFML's fullscreen crashed on macOS for an unknown reason, at least on SFML.Net 2.5.1 (not retested since), and macOS has its own
        // fullscreen (the window's green button). Ignored there even if saved as on
        public static bool CanUseFullScreen => !OperatingSystem.IsMacOS();
        static bool isFullScreen => (Options.main.fullScreen || Debug.main?.forceFullScreen == true) && CanUseFullScreen;

        public static RenderWindow CreateWindow()
        {
            RenderWindow newWindow;

            if (!isFullScreen)
            {
                newWindow = new RenderWindow(new VideoMode(ClassicScreenW * windowScale, ScreenH * windowScale), Versions.GameName);
            }
            else
            {
                newWindow = new RenderWindow(new VideoMode(VideoMode.DesktopMode.Width, VideoMode.DesktopMode.Height), Versions.GameName, Styles.Fullscreen);
            }

            ApplyFrameRateLimit(newWindow);

            newWindow.SetMouseCursorVisible(!isFullScreen);

            var image = new SFML.Graphics.Image(Assets.GetAssetFilePath("images/icon.png").fullPath);
            newWindow.SetIcon(image.Size.X, image.Size.Y, image.Pixels);

            newWindow.Closed += new EventHandler(OnClosed);
            newWindow.Resized += new EventHandler<SizeEventArgs>(OnWindowResized);
            newWindow.KeyPressed += new EventHandler<KeyEventArgs>(OnKeyPressed);
            newWindow.KeyReleased += new EventHandler<KeyEventArgs>(OnKeyReleased);
            newWindow.JoystickButtonPressed += new EventHandler<JoystickButtonEventArgs>(OnJoystickButtonPressed);
            newWindow.JoystickButtonReleased += new EventHandler<JoystickButtonEventArgs>(OnJoystickButtonReleased);
            newWindow.JoystickMoved += new EventHandler<JoystickMoveEventArgs>(OnJoystickMoved);

            return newWindow;
        }

        // The simulation always steps at 60 per second, so a 30 FPS render runs two steps per rendered frame
        public static int simStepsPerRender => Options.main.renderAt30Fps ? 2 : 1;

        public static void ApplyFrameRateLimit(RenderWindow targetWindow)
        {
            if (Debug.main?.unlimitedFPS == true) return;

            nextPacedFrameTimestamp = 0;
            isVsyncPacing = false;
            // Measured again, since a different window or mode can be on a different monitor
            vsyncHoldsSixty = null;
            pacedFps = Options.main.renderAt30Fps ? 30 : 60;
            // Vsync prevents tearing, and on a monitor clearly faster than the frame rate it doesn't fight the pacing. macOS ignores it
            targetWindow.SetVerticalSyncEnabled(!OperatingSystem.IsMacOS());
            targetWindow.SetFramerateLimit(0);
        }

        // A 60 FPS timer on top of a ~60 Hz monitor's vsync makes frames miss refreshes, which shows as jitter when the camera moves (and was
        // seen with black checkerboard tile flicker on one NVIDIA machine). So vsync paces alone wherever it's measured to hold the game to about
        // 60 FPS, and WaitForPacedFrame paces everywhere else: faster monitors, vsync forced off in the driver, macOS and 30 FPS
        const int MaxVsyncPacedFps = 65;
        const double VsyncCheckSeconds = 0.5;
        // Null until measured. False sticks until ApplyFrameRateLimit runs again, since vsync pacing would run the game fast meanwhile
        static bool? vsyncHoldsSixty;
        static bool isVsyncPacing;
        static int vsyncCheckFrames;
        // A hitch's queued frames can make one check read fast on a 60 Hz monitor, so it takes a few in a row to give up on vsync pacing
        const int FastVsyncChecksToGiveUp = 2;
        static int fastVsyncChecks;
        static long vsyncCheckStartTimestamp;

        static void UpdateVsyncPacing()
        {
            if (OperatingSystem.IsMacOS() || Options.main.renderAt30Fps || Debug.main?.unlimitedFPS == true || Debug.main?.fastForwardFpsUnlocked == true)
            {
                canVsyncBlockDraws = false;
                SetVsyncPacing(false);
                return;
            }

            // Even when the timer paces, since vsync stays on, and vsyncHoldsSixty can be wrongly false after a burst of queued frames
            canVsyncBlockDraws = true;

            // Vsync may not wait while minimized, so an unfocused window doesn't rely on it
            SetVsyncPacing(vsyncHoldsSixty != false && window.HasFocus());
            if (!isVsyncPacing) return;

            // Keeps measuring, since a slow frame rate can hide a faster monitor until the load drops
            vsyncCheckFrames++;
            double checkSeconds = Stopwatch.GetElapsedTime(vsyncCheckStartTimestamp).TotalSeconds;
            if (checkSeconds < VsyncCheckSeconds) return;
            fastVsyncChecks = vsyncCheckFrames / checkSeconds > MaxVsyncPacedFps ? fastVsyncChecks + 1 : 0;
            vsyncHoldsSixty = fastVsyncChecks < FastVsyncChecksToGiveUp;
            vsyncCheckFrames = 0;
            vsyncCheckStartTimestamp = Stopwatch.GetTimestamp();
            if (vsyncHoldsSixty == false) SetVsyncPacing(false);
        }

        static void SetVsyncPacing(bool value)
        {
            if (value == isVsyncPacing) return;
            isVsyncPacing = value;
            pacedFps = value ? 0 : (Options.main.renderAt30Fps ? 30 : 60);
            nextPacedFrameTimestamp = 0;
            fastVsyncChecks = 0;
            vsyncCheckFrames = 0;
            vsyncCheckStartTimestamp = Stopwatch.GetTimestamp();
        }

        // Waits for the next frame on a fixed timeline, so a late wake up shortens the next wait instead of lowering the frame rate.
        // Sleeps most of the way, then spins the last bit since sleeps can overshoot
        static void WaitForPacedFrame()
        {
            if (pacedFps == 0 || Debug.main?.unlimitedFPS == true || Debug.main?.isFastForwarding == true)
            {
                nextPacedFrameTimestamp = 0;
                return;
            }

            long frameTicks = Stopwatch.Frequency / pacedFps;
            long now = Stopwatch.GetTimestamp();
            nextPacedFrameTimestamp += frameTicks;
            // A frame that ran long restarts the timeline, so the next few don't rush to catch up
            if (nextPacedFrameTimestamp < now - frameTicks)
            {
                nextPacedFrameTimestamp = now;
                return;
            }

            while (nextPacedFrameTimestamp - Stopwatch.GetTimestamp() > pacingSpinTicks)
            {
                Thread.Sleep(1);
            }
            while (Stopwatch.GetTimestamp() < nextPacedFrameTimestamp)
            {
                Thread.SpinWait(20);
            }
        }

        static void ApplyLaunchWindowPosition()
        {
            if (!isFullScreen && Debug.main is { windowWidth: uint width, windowHeight: uint height })
            {
                window.Size = new Vector2u(width, height);
            }

            int? windowX = Debug.main?.windowX;
            int? windowY = Debug.main?.windowY;
            if (windowX == null || windowY == null)
            {
                return;
            }

            window.Position = new Vector2i(windowX.Value, windowY.Value);
        }

        public static void StartGameLoop()
        {
#if WINDOWS
            WindowsNative.UsePreciseSleeps();
#endif
            Clock fpsClock = new Clock();

            while (window.IsOpen)
            {
                long frameStartTimestamp = Stopwatch.GetTimestamp();

                // GC measuring uses Debug.main, not perfDebug, so the GC report counts hitches with the perf overlay hidden too
                Debug.main?.StartGcFrameMeasure();

                Debug? perfDebug = Debug.main;
                if (perfDebug != null && !perfDebug.showPerfMetrics)
                {
                    perfDebug = null;
                }

                bool measureAllocThisFrame = perfDebug?.measureAllocPerfAutomatically == true;

                if (perfDebug != null && measureAllocThisFrame)
                {
                    perfDebug.StartAllocMeasure();
                }

                spf = MyMath.Clamp(fpsClock.Restart().AsSeconds(), 0, 1);
                if (spf > 0)
                {
                    fps = MyMath.Clamp(1 / spf, 0, 10000);
                }
                UpdateFpsText();
                UpdateVsyncPacing();

                input.Update(window);

                window.Clear(SFML.Graphics.Color.Transparent);

                // Update section
                if (perfDebug != null)
                {
                    perfDebug.StartUpdateMeasure();
                }
                bool fastForwarding = Debug.main?.isFastForwarding == true;
                long fastForwardEndTicks = Stopwatch.GetTimestamp() + fastForwardSimBudgetTicks;
                int stepCount = 0;
                // After Clear, where the driver can wait for vsync, so that wait isn't taken out of the bots' time
                long updateStartTimestamp = Stopwatch.GetTimestamp();
                do
                {
                    // Drained per step, not per rendered frame, so bots get the same async work throughput per step at any frame rate
                    MainThreadDispatcher.Drain();

                    // Input was polled once for this rendered frame, so presses only count on its first step or a single tap would register on every step
                    input.suppressPressed = stepCount > 0;
                    stepDeadlineTimestamp = fastForwarding ? long.MaxValue : GetStepDeadline(updateStartTimestamp, stepCount);
                    Update();
                    stepCount++;
                }
                while (fastForwarding
                    ? window.IsOpen && Stopwatch.GetTimestamp() < fastForwardEndTicks
                    : stepCount < simStepsPerRender);
                input.suppressPressed = false;
                lastFrameSimSteps = stepCount;
                long updateTicks = Stopwatch.GetTimestamp() - updateStartTimestamp;
                if (perfDebug != null)
                {
                    perfDebug.EndUpdateMeasure(Match.current?.world, stepCount);
                }

                // Render section
                if (perfDebug != null)
                {
                    perfDebug.StartRenderMeasure();
                }
                long renderStartTimestamp = Stopwatch.GetTimestamp();
                gpuSubmitStartTimestamp = 0;
                earlyGpuDrawTicks = 0;
                RenderGuarded(perfDebug);
                lastRenderTicks = Stopwatch.GetTimestamp() - renderStartTimestamp;
                lastRenderWorkTicks = canVsyncBlockDraws && gpuSubmitStartTimestamp != 0
                    ? gpuSubmitStartTimestamp - renderStartTimestamp - earlyGpuDrawTicks
                    : lastRenderTicks;
                lastFrameWorkFraction = (updateTicks + lastRenderWorkTicks) / (float)(Stopwatch.Frequency * simStepsPerRender / 60);
                if (perfDebug != null)
                {
                    perfDebug.EndRenderMeasure();
                }

                // Before Display, since the window's contents are undefined once it swaps buffers
                if (input.IsFreshPressed(Control.Screenshot))
                {
                    SaveScreenshot();
                }

                // Before Display, so frames are presented at a steady time instead of whenever the frame's work happened to finish, which
                // could straddle a display refresh and show as 30 FPS
                WaitForPacedFrame();

                // Display section
                if (perfDebug != null)
                {
                    perfDebug.StartDisplayMeasure();
                }
                long displayStartTimestamp = Stopwatch.GetTimestamp();
                window.Display();
                long displayTicks = Stopwatch.GetTimestamp() - displayStartTimestamp;
                if (perfDebug != null)
                {
                    perfDebug.EndDisplayMeasure();
                }
                if (perfDebug != null && measureAllocThisFrame)
                {
                    perfDebug.EndAllocMeasure();
                }

                if (perfDebug != null)
                {
                    perfDebug.AddFrameMemoryMetrics();
                }

                Debug.main?.EndGcFrameMeasure();
                Debug.main?.RecordFrameTime(frameStartTimestamp, updateTicks, lastRenderTicks, displayTicks, lastFrameSimSteps);

                time += spf;
                frameCount++;
            }
        }

        static void UpdateFpsText()
        {
            fpsWindowFrames++;
            fpsWindowSimSteps += lastFrameSimSteps;
            fpsWindowSeconds += spf;
            if (fpsWindowSeconds < FpsTextWindowSeconds)
            {
                return;
            }

            fpsText.Clear().Append("FPS: ").AppendFormatted((int)MathF.Round(fpsWindowFrames / fpsWindowSeconds));

            // FPS counts rendered frames. Debug builds also show the sim rate when it differs, i.e. while fast forwarding or rendering at 30 FPS
            if (Debug.main != null && fpsWindowSimSteps != fpsWindowFrames)
            {
                fpsText.Append(" (sim: ").AppendFormatted((int)MathF.Round(fpsWindowSimSteps / fpsWindowSeconds)).Append("/s)");
            }

            fpsWindowFrames = 0;
            fpsWindowSeconds = 0;
            fpsWindowSimSteps = 0;
        }

        // Wrap draws made straight to a render texture during Render, rather than through a Drawer, so waits on vsync in them don't take
        // time from the bots. Can't be nested
        public static void StartEarlyGpuDraws()
        {
            earlyGpuDrawStartTimestamp = Stopwatch.GetTimestamp();
        }

        public static void EndEarlyGpuDraws()
        {
            earlyGpuDrawTicks += Stopwatch.GetTimestamp() - earlyGpuDrawStartTimestamp;
        }

        static long GetStepDeadline(long updateStartTimestamp, int stepIndex)
        {
            long frameTicks = Stopwatch.Frequency * simStepsPerRender / 60;
            long marginTicks = Stopwatch.Frequency * FrameMarginMs / 1000;
            long stepTicks = (frameTicks - lastRenderWorkTicks - marginTicks) / simStepsPerRender;
            return updateStartTimestamp + ((stepIndex + 1) * stepTicks);
        }

        static void Update()
        {
            Debug.main?.Update();
            Menu? menuBeforeUpdate = Menu.current;
            Menu.current?.Update();
            Menu.changedThisUpdate = Menu.current != menuBeforeUpdate;
            Match.current?.Update();
            ReplayFiles.AutoSaveLastReplay(Match.current, leaving: false);
            MusicManager.main.Update();
        }

        const int MaxConsecutiveRenderFailures = 60;
        const int RenderFailureLogIntervalFrames = 60;
        static int consecutiveRenderFailures;
        static int lastRenderFailureLogFrame = -RenderFailureLogIntervalFrames;

        // Rendering isn't simulation, so a failed frame is skipped rather than fatal. Drawers rebuild all their state each frame, so nothing carries over
        static void RenderGuarded(Debug? perfDebug)
        {
            try
            {
                Render(perfDebug);
                consecutiveRenderFailures = 0;
            }
            catch (Exception ex) when (!Debugger.IsAttached)
            {
                consecutiveRenderFailures++;
                if (frameCount - lastRenderFailureLogFrame >= RenderFailureLogIntervalFrames)
                {
                    lastRenderFailureLogFrame = frameCount;
                    Logger.LogRelease($"Render failed, skipping frame ({consecutiveRenderFailures} in a row): {ex}");
                }

                if (consecutiveRenderFailures >= MaxConsecutiveRenderFailures)
                {
                    throw;
                }
            }
        }

        static void Render(Debug? perfDebug)
        {
            UpdateScreenSize();
            Camera? camera = Match.current?.world?.camera;
            worldDrawer.Resize(camera?.canvasW ?? ScreenW);

            // The view has to be known as of PreRender (not just at PostRender, like before) since draw calls issued between
            // the two, by Menu/Match's Render() below, use the drawer's current view to cull anything outside it as they come in
            worldDrawer.PreRender(camera?.view);
            hudDrawer.PreRender();
            menuDrawer.PreRender();

            debugDrawer.PreRender();

            Menu.current?.Render();
            Match.current?.Render();
            Debug.main?.polishTweaker.Render(menuDrawer);

            // In a match the HUD draws the corner text instead, and the version isn't shown
            if (Match.current?.world == null)
            {
                menuDrawer.DrawText(VersionText, ClassicScreenW - 2, 2, AlignX.Right, fontType: FontType.Small, letterSpacing: -1);
                if (Options.main.showFps)
                {
                    int lineHeight = BitmapFont.FromFontType(FontType.Small).charHeight + Drawer.DefaultLineSpacing;
                    menuDrawer.DrawText(fpsText, ClassicScreenW - 2, 2 + lineHeight, AlignX.Right, fontType: FontType.Small, letterSpacing: -1);
                }
                if (time < screenshotStatusEndTime)
                {
                    menuDrawer.DrawText(screenshotStatusText, 2, 2, AlignX.Left, fontType: FontType.Small, letterSpacing: -1);
                }
            }

            gpuSubmitStartTimestamp = Stopwatch.GetTimestamp();

            // It may have been a little cleaner if worldDrawer lived on the world, but then we'd have to tear down and recreate the drawer's render texture every time
            worldDrawer.PostRender();
            hudDrawer.PostRender();
            menuDrawer.PostRender();

            long debugBeforeAllocBytes = 0;
            if (perfDebug != null)
            {
                perfDebug.StartDebugRenderMeasure(out debugBeforeAllocBytes);
            }
            if (Debug.main?.debugProfileMode == false)
            {
                Debug.main?.RenderToScreen(debugDrawer);
                debugDrawer.PostRender();
            }
            if (perfDebug != null)
            {
                perfDebug.EndDebugRenderMeasure(debugBeforeAllocBytes);
            }

            // In high fidelity mode each drawer above already drew straight onto the window, at its native resolution; nothing left to composite
            if (!highFidelity)
            {
                // High fidelity mode's drawers point the window's view at their own letterboxed logical view while drawing straight onto it; undo that before using window-pixel coordinates below
                RefreshWindowView();

                screenTexture.Clear(SFML.Graphics.Color.Black);
                DrawToScreenTexture(worldDrawer);
                DrawToScreenTexture(hudDrawer);
                DrawToScreenTexture(menuDrawer);
                DrawToScreenTexture(debugDrawer);
                screenTexture.Display();

                PresentScreenTexture();
            }
        }

        static void DrawToScreenTexture(Drawer drawer)
        {
            drawerSprite.Texture = drawer.renderTexture.Texture;
            int width = (int)drawer.renderTexture.Size.X;
            drawerSprite.TextureRect = new SFML.Graphics.IntRect(0, 0, width, ScreenH);
            drawerSprite.Position = new Vector2f((ScreenW - width) / 2, 0);
            screenTexture.Draw(drawerSprite);
        }

        // Scales the composited screenTexture to fit the window, preserving aspect ratio and centering (letterboxed)
        static void PresentScreenTexture()
        {
            float scale = GetLetterboxScale();
            float w = ScreenW * scale;
            float h = ScreenH * scale;

            screenSprite.Texture = screenTexture.Texture;
            screenSprite.TextureRect = new SFML.Graphics.IntRect(0, 0, ScreenW, ScreenH);
            screenSprite.Position = new Vector2f(MathF.Floor((windowW - w) / 2), MathF.Floor((windowH - h) / 2));
            screenSprite.Scale = new Vector2f(scale, scale);
            window.Draw(screenSprite);
        }

        const string VersionText = "v" + Versions.EngineVersion;

        static readonly StringBuilder cornerText = new();

        // The HUD's top right corner text in a match: the screenshot status while it's showing, else the FPS and input delay. Null if there's nothing to show
        public static StringBuilder? GetCornerText()
        {
            if (time < screenshotStatusEndTime) return screenshotStatusText;

            cornerText.Clear();
            if (Options.main.showFps) cornerText.Append(fpsText);
            // Means nothing once dead or spectating
            if (Options.main.showInputDelay && Match.current is OnlineMatch { onlineWorldHost.inputSyncer: InputSyncer inputSyncer } match && match.world?.mainCharacter?.IsAlive() == true)
            {
                if (cornerText.Length > 0) cornerText.Append('\n');
                int delayMs = (int)MathF.Round(inputSyncer.delayFrames * 1000 / 60f);
                cornerText.Append("Delay: ").AppendFormatted(inputSyncer.delayFrames).Append(" (").AppendFormatted(delayMs).Append(" ms)");
            }
            return cornerText.Length > 0 ? cornerText : null;
        }

        // The capture is taken from the frame already rendered before the status text is set, so the text never ends up in it
        static void SaveScreenshot()
        {
            string? fileName = TrySaveScreenshot();
            screenshotStatusText.Clear();
            if (fileName != null) screenshotStatusText.Append("Saved screenshot ").Append(fileName);
            else screenshotStatusText.Append("Screenshot failed");
            screenshotStatusEndTime = time + ScreenshotStatusSeconds;
        }

        // The saved file's name, or null if it failed
        static string? TrySaveScreenshot()
        {
            try
            {
                using SFML.Graphics.Image image = CaptureScreenshotImage();

                FilePath? filePath = Debug.main != null
                    ? PathConstants.debugFolderPath.AppendFile("zbr_screenshot.png")
                    : ReserveScreenshotFile();
                if (filePath == null) return null;
                if (image.SaveToFile(filePath.fullPath)) return filePath.fileNameWithExt;
                // Only the reserved, still empty file. The debug one is overwritten in place each time
                if (Debug.main == null) filePath.Delete();
                return null;
            }
            catch
            {
                // A failed screenshot (i.e. unwritable save folder) shouldn't crash the game
                return null;
            }
        }

        // The game area at its native 256x224, without the letterbox bars. Kept small so saving it doesn't hitch the frame
        static SFML.Graphics.Image CaptureScreenshotImage()
        {
            if (!highFidelity)
            {
                return screenTexture.Texture.CopyToImage();
            }

            // High fidelity mode draws straight onto the window, so the frame is cut out of the window's letterbox area and scaled down
            float scale = GetLetterboxScale();
            uint w = Math.Clamp((uint)MathF.Round(ScreenW * scale), 1, windowW);
            uint h = Math.Clamp((uint)MathF.Round(ScreenH * scale), 1, windowH);
            using Texture windowTexture = new Texture(windowW, windowH);
            windowTexture.Update(window);
            using SFML.Graphics.Image windowImage = windowTexture.CopyToImage();
            using SFML.Graphics.Image gameAreaImage = new SFML.Graphics.Image(w, h);
            gameAreaImage.Copy(windowImage, 0, 0, new SFML.Graphics.IntRect((int)(windowW - w) / 2, (int)(windowH - h) / 2, (int)w, (int)h));
            return Helpers.ScaleDownImage(gameAreaImage, (uint)ScreenW, ScreenH);
        }

        // An empty, never before used timestamped file in the screenshots folder, so no existing screenshot is overwritten
        static FilePath? ReserveScreenshotFile()
        {
            FolderPath folderPath = PathConstants.gameOutputFolderPath.AppendFolder("screenshots");
            string baseName = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            for (int i = 0; i < 100; i++)
            {
                FilePath filePath = folderPath.AppendFile(i == 0 ? $"{baseName}.png" : $"{baseName}_{i + 1}.png");
                if (filePath.TryCreateNew()) return filePath;
            }
            return null;
        }

        // With integer scaling, a whole number so every game pixel is equally wide, since a fractional nearest-neighbor scale
        // draws uneven pixel columns, i.e. when macOS clamps the window to the screen height or the window is dragged to any size
        public static float GetLetterboxScale()
        {
            float scale = MathF.Min((float)windowW / ScreenW, (float)windowH / ScreenH);
            return IsIntegerScaling() && scale >= 1 ? MathF.Floor(scale) : scale;
        }

        static bool IsIntegerScaling()
        {
            // A window sized by launch args (i.e. a match test grid cell) fills it, since a whole number scale could leave it mostly black
            if (Debug.main?.windowWidth != null) return false;
            // A zoomed world's pixels are a fraction of the scale, so whole number scaling couldn't keep them even anyway
            if (Match.current?.world?.camera?.zoom > 1) return false;
            return isFullScreen ? Options.main.fullScreenIntegerScaling : Options.main.windowIntegerScaling;
        }

        // Fills the window's width at whatever scale its height gets, so there are no side bars up to the max width
        static int GetFittedScreenW()
        {
            bool allowsCustomAspect = Match.current?.world?.camera?.fillsScreenWidth == true;
            bool hudFillsWidth = HudLayouts.current?.gui.fillsScreenWidth == true;
            if ((!hudFillsWidth && !allowsCustomAspect) || windowH == 0) return ClassicScreenW;
            float heightScale = (float)windowH / ScreenH;
            if (IsIntegerScaling() && heightScale >= 1) heightScale = MathF.Floor(heightScale);
            return Math.Clamp((int)(windowW / heightScale), ClassicScreenW, MaxScreenW);
        }

        static void UpdateScreenSize()
        {
            int screenW = GetFittedScreenW();
            if (screenW == ScreenW) return;
            ScreenW = screenW;
            hudDrawer.Resize(ScreenW);
            debugDrawer.Resize(ScreenW);
            screenTexture.Dispose();
            screenTexture = new RenderTexture((uint)ScreenW, ScreenH);
        }

        public static SFML.Graphics.FloatRect GetLetterboxViewport() => GetLetterboxViewport(ScreenW);

        // Normalized [0,1] letterbox rect matching PresentScreenTexture's pixel math, for drawers that render straight onto the window in high fidelity mode
        // A drawer narrower than the screen is centered in it
        public static SFML.Graphics.FloatRect GetLetterboxViewport(int drawerWidth)
        {
            float scale = GetLetterboxScale();
            float w = ScreenW * scale;
            float h = ScreenH * scale;
            float drawerW = drawerWidth * scale;

            return new SFML.Graphics.FloatRect(
                (MathF.Floor((windowW - w) / 2) + MathF.Floor((w - drawerW) / 2)) / windowW,
                MathF.Floor((windowH - h) / 2) / windowH,
                drawerW / windowW,
                h / windowH);
        }

        public static void OnFullScreenChange()
        {
            window.Close();
            window.Dispose();
            window = CreateWindow();
            RefreshWindowView();
        }

        public static void OnWindowScaleChange()
        {
            // windowScale only applies to the windowed-mode window size (see CreateWindow); while fullscreen, the new
            // value just takes effect next time fullscreen is turned off and CreateWindow runs again
            if (isFullScreen)
            {
                return;
            }

            window.Size = new Vector2u(ClassicScreenW * windowScale, ScreenH * windowScale);
            RefreshWindowView();
        }

        static readonly View windowPixelView = new View();

        // Changing window.Size (or the user dragging the window's edge) doesn't move the window's view to match,
        // so without this it keeps mapping the whole (now differently-sized) window through the old-sized view,
        // stretching everything drawn straight to the window (i.e. screenSprite in PresentScreenTexture).
        // Also re-applied every frame before PresentScreenTexture, since high fidelity mode's drawers leave the
        // window's active view pointed at their own letterboxed logical view after drawing straight onto it
        static void RefreshWindowView()
        {
            windowPixelView.Reset(new FloatRect(0, 0, windowW, windowH));
            window.SetView(windowPixelView);
        }

        public static bool HasFocus()
        {
            return window.HasFocus();
        }

        // Only for global sounds, not actor/world ones
        public static void PlaySound(string soundName)
        {
            var sound = Assets.GetSound(soundName);
            sound.Volume = Options.main.soundVolume;
            sound.Play();
        }

        private static void OnWindowResized(object? sender, SizeEventArgs e)
        {
            RefreshWindowView();
        }

        private static void OnKeyPressed(object? sender, KeyEventArgs e)
        {
            input.OnKeyPressed(e.Code);
        }

        private static void OnKeyReleased(object? sender, KeyEventArgs e)
        {
            input.OnKeyReleased(e.Code);
        }

        private static void OnJoystickButtonPressed(object? sender, JoystickButtonEventArgs e)
        {
            input.OnButtonPressed(e.JoystickId, e.Button);
        }

        private static void OnJoystickButtonReleased(object? sender, JoystickButtonEventArgs e)
        {
            input.OnButtonReleased(e.JoystickId, e.Button);
        }

        private static void OnJoystickMoved(object? sender, JoystickMoveEventArgs e)
        {
            input.OnAxisMoved(e.JoystickId, e.Axis, e.Position);
        }

        static bool hasShutdown;

        // Safe to call from any exit path (window closed, menu quit, fatal error). Only runs once
        public static void Shutdown(bool crashed = false)
        {
            if (hasShutdown) return;
            hasShutdown = true;

            try
            {
                bool isOnline = Match.current is OnlineMatch;
                Match.current?.Leave(crashed ? MatchDisconnectMessages.CrashedReason : MatchDisconnectMessages.ManualLeaveReason, false);
                // The goodbyes to the other players and the master server are sent from another thread, and exiting right away can lose them
                if (isOnline) Thread.Sleep(100);
                Options.main.SaveToFile();
            }
            finally
            {
                window?.Close();
            }
        }

        private static void OnClosed(object? sender, EventArgs e)
        {
            Shutdown();
        }
    }
}
