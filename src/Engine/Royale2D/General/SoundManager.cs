using SFML.Audio;
using SFML.System;
using Shared;

namespace Royale2D
{
    public class SoundManager
    {
        public List<SoundInstance> soundInstances = [];

        public static Dictionary<int, Sound> soundPool = new Dictionary<int, Sound>();
        public static int autoIncSoundId;

        // Every SFML Sound holds an OpenAL source until disposed. Past the limit, new sounds silently fail (no exception) and can garble other sounds
        const int OpenALSourceLimit = 256;
        const int MusicSourceCount = 2;
        public const int DefaultThrottleFrames = 10;
        static bool loggedSourceLimit;

        public void Update(Camera camera)
        {
            for (int i = soundInstances.Count - 1; i >= 0; i--)
            {
                SoundInstance soundInstance = soundInstances[i];
                soundInstance.Update();
                if (soundInstance.isOver)
                {
                    soundInstances.RemoveAt(i);
                    RemoveSoundFromPool(soundInstance.id);
                }
                else
                {
                    Sound? sound = soundPool.GetValueOrDefault(soundInstance.id);
                    if (sound == null)
                    {
                        CheckSourceLimit();
                        // Placed around the listener only to pan it, so no attenuation from OpenAL on top of GetVolume's. OpenAL only pans mono sounds, stereo ones play centered
                        sound = new Sound(soundInstance.soundBuffer) { RelativeToListener = true, Attenuation = 0, Pitch = soundInstance.pitch };
                        SetVolumeAndPan(sound, soundInstance, camera);
                        sound.Play();
                        soundPool[soundInstance.id] = sound;
                    }
                    else
                    {
                        SetVolumeAndPan(sound, soundInstance, camera);
                    }
                }
            }
        }

        // Returns whether the sound was added, rather than skipped as a duplicate or throttled. A voice passes its own buffer, since
        // voices are looked up apart from sounds (see Character.PlayVoice). An actor plays at most one voice at a time, so a new one stops the last
        public bool AddSound(string soundName, Actor actor, bool dontAddIfExistsOnActor, int throttleFrames = DefaultThrottleFrames, object? owner = null, SoundBuffer? voice = null, float pitch = 1)
        {
            bool isVoice = voice != null;
            if (dontAddIfExistsOnActor)
            {
                foreach (SoundInstance si in soundInstances)
                {
                    if (si.actor == actor && si.soundName == soundName)
                    {
                        return false;
                    }
                }
            }

            SoundBuffer soundBuffer = voice ?? Assets.GetSoundBuffer(soundName);

            // Throttle same sounds that are close by and played recently. Other actors only throttle if the audio is the same too, so a skin's voice isn't dropped for a nearby default one
            foreach (SoundInstance si in soundInstances)
            {
                if (actor.section == si.actor.section && actor.pos.RoughDistTo(si.actor.pos) < 100 && soundName == si.soundName && isVoice == si.isVoice && si.frameTime < throttleFrames &&
                    (si.actor == actor || si.soundBuffer == soundBuffer))
                {
                    return false;
                }
            }

            if (isVoice)
            {
                StopVoice(actor);
            }

            var soundInstance = new SoundInstance(soundName, soundBuffer, actor, isVoice, owner, pitch);
            soundInstances.Add(soundInstance);
            return true;
        }

        void StopVoice(Actor actor)
        {
            for (int i = soundInstances.Count - 1; i >= 0; i--)
            {
                SoundInstance soundInstance = soundInstances[i];
                if (soundInstance.actor == actor && soundInstance.isVoice)
                {
                    soundInstances.RemoveAt(i);
                    RemoveSoundFromPool(soundInstance.id);
                }
            }
        }

        // Cancels every sound played with this owner, i.e. a state's sounds when it's interrupted
        public void StopSounds(object owner)
        {
            for (int i = soundInstances.Count - 1; i >= 0; i--)
            {
                SoundInstance soundInstance = soundInstances[i];
                if (soundInstance.owner == owner)
                {
                    soundInstances.RemoveAt(i);
                    RemoveSoundFromPool(soundInstance.id);
                }
            }
        }

        static void SetVolumeAndPan(Sound sound, SoundInstance soundInstance, Camera camera)
        {
            sound.Volume = soundInstance.GetVolume(camera);
            float pan = soundInstance.GetPan(camera);
            sound.Position = new Vector3f(pan, 0, -MathF.Sqrt(1 - pan * pan));
        }

        public static bool IsFluteTune(string soundName)
        {
            return soundName is "flute 1" or "flute 2";
        }

        // How much to duck the music, by the loudest flute tune heard, so several flute players duck it no more than the closest one
        public float GetMusicDuckAmount(Camera camera)
        {
            float duckAmount = 0;
            foreach (SoundInstance si in soundInstances)
            {
                if (IsFluteTune(si.soundName))
                {
                    duckAmount = MathF.Max(duckAmount, si.GetDistanceFade(camera));
                }
            }
            return duckAmount;
        }

        static void CheckSourceLimit()
        {
            int sourcesInUse = Assets.sounds.Count + soundPool.Count + MusicSourceCount;
            if (sourcesInUse < OpenALSourceLimit)
            {
                loggedSourceLimit = false;
                return;
            }

            if (loggedSourceLimit) return;
            loggedSourceLimit = true;
            Logger.Log($"OpenAL source limit reached: {sourcesInUse} sources in use");
#if DEBUG
            if (System.Diagnostics.Debugger.IsAttached)
            {
                System.Diagnostics.Debugger.Break();
            }
#endif
        }

        public static void StopAll()
        {
            foreach (Sound sound in soundPool.Values)
            {
                sound.Stop();
                sound.Dispose();
            }
            soundPool.Clear();
        }

        static void RemoveSoundFromPool(int id)
        {
            Sound? sound = soundPool.GetValueOrDefault(id);
            if (sound == null)
            {
                return;
            }

            sound.Stop();
            sound.Dispose();
            soundPool.Remove(id);
        }
    }

    // Only to be used in World, main menu just use Game.PlaySound()
    public class SoundInstance
    {
        // The requested name, used for matching (throttling, stopping, looping). The buffer may be a skin's override of it
        public string soundName;
        public SoundBuffer soundBuffer;
        public bool isVoice;
        public Actor actor;     // We don't have actor component with sounds, but go the other way around, because the actor can be destroyed before its sound is
        // Whatever the sound is tied to, so it can be cancelled along with it (see SoundManager.StopSounds). Null if it always plays out
        public object? owner;
        public int frameTime;
        public int maxFrameTime;
        public int id;
        // Also speeds the sound up, i.e. 2 is an octave up at double speed
        public float pitch;
        // The flute is heard from unusually far, a weakness for giving away where its player is
        float rangeScale;

        public bool isOver => frameTime >= maxFrameTime;

        public SoundInstance(string soundName, SoundBuffer soundBuffer, Actor actor, bool isVoice, object? owner, float pitch)
        {
            this.pitch = pitch;
            this.soundName = soundName;
            this.soundBuffer = soundBuffer;
            this.isVoice = isVoice;
            this.actor = actor;
            this.owner = owner;
            this.id = SoundManager.autoIncSoundId++;
            rangeScale = SoundManager.IsFluteTune(soundName) ? 1.5f : 1;
            maxFrameTime = MyMath.Ceil(soundBuffer.Duration.AsMilliseconds() * (60 / 1000f) / pitch);
        }

        public void Update()
        {
            frameTime++;
        }

        public float GetVolume(Camera camera)
        {
            return GetDistanceFade(camera) * Options.main.soundVolume;
        }

        // 0 to 1, how loud the sound is from where the camera is, before the sound volume option
        public float GetDistanceFade(Camera camera)
        {
            if (!camera.enabled || camera.section != actor.section)
            {
                return 0;
            }
            else
            {
                // Tuned for the classic screen. A bigger view only stretches the fade out, by the square root of its scale,
                // so distant action stays faint instead of everything on screen playing at full volume
                float viewScale = camera.viewW / Game.ClassicScreenW;
                float minDist = 100 * rangeScale;
                float falloffDist = 156 * MathF.Sqrt(viewScale) * rangeScale;
                float distance = MyMath.ClampMin0(actor.GetRenderPos().DistanceTo(camera.targetPos.ToFdPoint()).floatVal - minDist);
                return MyMath.Clamp(1 - (distance / falloffDist), 0, 1);
            }
        }

        // -1 (all left) to 1 (all right), by how far across the view the sound is. Anything past the view's edge plays all on that side
        public float GetPan(Camera camera)
        {
            float dx = actor.GetRenderPos().x.floatVal - camera.targetPos.x;
            return MyMath.Clamp(dx / (camera.viewW / 2), -1, 1);
        }
    }
}
