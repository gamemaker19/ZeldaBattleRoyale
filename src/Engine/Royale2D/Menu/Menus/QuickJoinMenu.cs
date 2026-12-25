namespace Royale2D
{
    public class QuickJoinMenu : Menu
    {
        const int FramesPerSecond = 60;

        public MenuPos captionPos = new MenuPos(Game.HalfClassicScreenW, 73);
        public MenuPos messagePos = new MenuPos(Game.HalfClassicScreenW, 116);
        public string message;
        public Func<OnlineMatch> joinMatchFunc;
        Task<OnlineMatch>? joinTask;
        int nextJoinFrame;

        public QuickJoinMenu(Func<OnlineMatch> joinMatchFunc) : base(null)
        {
            this.title = "QUICK JOIN";
            this.message = Game.input.GetInputText($"{Control.MenuSelectPrimary}: Join now\nAuto retry enabled.");
            this.joinMatchFunc = joinMatchFunc;
            SetDefaultFooter($"{Control.MenuSelectPrimary}: Retry now");
        }

        public override void Update()
        {
            base.Update();
            UpdateJoinTask();
            if (Menu.current != this)
            {
                return;
            }

            if (Game.input.IsPressed(Control.MenuSelectPrimary))
            {
                nextJoinFrame = time;
            }

            TryStartJoinRequest();
        }

        public override void Render()
        {
            base.Render();
            drawer.DrawText(message, messagePos.x, messagePos.y, alignX: AlignX.Center);
        }

        void TryStartJoinRequest()
        {
            if (joinTask != null || time < nextJoinFrame)
            {
                return;
            }

            message = "Joining...";
            joinTask = Task.Run(joinMatchFunc);
        }

        void UpdateJoinTask()
        {
            if (joinTask == null || !joinTask.IsCompleted)
            {
                return;
            }

            Task<OnlineMatch> completedTask = joinTask;
            joinTask = null;

            if (completedTask.Status == TaskStatus.RanToCompletion)
            {
                OnlineMatch onlineMatch = completedTask.Result;
                Match.current = onlineMatch;
                ChangeMenu(new MatchLobbyMenu(this, onlineMatch));
                return;
            }

            Exception? exception = completedTask.Exception?.GetBaseException();
            message = exception == null ? "Join failed." : "Join failed:\n" + string.Join("\n", BitmapFont.FromFontType(FontType.Normal).WrapText(exception.Message, Game.ClassicScreenW - 20));
            nextJoinFrame = time + GetRetryFrameCount();
        }

        int GetRetryFrameCount()
        {
            int retrySeconds = Debug.main?.quickJoinRetrySeconds ?? 1;
            return Math.Max(1, retrySeconds) * FramesPerSecond;
        }
    }
}
