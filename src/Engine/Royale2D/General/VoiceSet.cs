using SFML.Audio;
using Shared;
using SkinConversion;

namespace Royale2D
{
    // Voices by name, from files like "hurt.wav", with numbered variants ("hurt.2.wav") picked at random per play.
    // Only buffers are created here, not SFML Sounds, since each Sound holds one of the limited OpenAL sources for its lifetime.
    // Which voices exist comes from file names alone, so a skin's voices are only decoded when a match uses it (see Assets.LoadMatchSkins)
    public class VoiceSet
    {
        // Skin voices are leveled to this loudness (see AudioLoudness) on load, since there can be many and they come from anywhere.
        // A volume in a file name is then relative to it, i.e. "hurt.v80.wav" plays at 80% of the leveled loudness
        public const float SkinVoiceLoudness = 0.25f;

        readonly Dictionary<string, List<FilePath>> filesByName = [];
        Dictionary<string, SoundBuffer[]>? variantsByName;
        readonly float? levelTo;

        public bool isEmpty => filesByName.Count == 0;

        public VoiceSet(float? levelTo = null)
        {
            this.levelTo = levelTo;
        }

        public void AddFiles(IEnumerable<FilePath> filePaths)
        {
            List<FilePath> sortedFilePaths = filePaths.ToList();
            sortedFilePaths.Sort((a, b) => string.CompareOrdinal(a.fileNameNoExt, b.fileNameNoExt));
            foreach (FilePath filePath in sortedFilePaths)
            {
                string name = SkinVoicesFile.GetSoundName(filePath);
                if (!filesByName.TryGetValue(name, out List<FilePath>? files))
                {
                    files = [];
                    filesByName[name] = files;
                }
                files.Add(filePath);
            }
        }

        // After AddFiles. A voice with its own files keeps them
        public void ShareSounds(Dictionary<string, string> soundNamesByVoice)
        {
            foreach ((string voiceName, string soundName) in soundNamesByVoice)
            {
                filesByName.TryAdd(voiceName, filesByName[soundName]);
            }
        }

        // Before either set loads
        public void AddMissing(VoiceSet other)
        {
            foreach ((string name, List<FilePath> files) in other.filesByName)
            {
                filesByName.TryAdd(name, files);
            }
        }

        public bool Has(string name)
        {
            return filesByName.ContainsKey(name);
        }

        public void CheckPlayable()
        {
            foreach (FilePath filePath in filesByName.Values.Distinct().SelectMany(files => files)) AudioFileVolume.CheckPlayable(filePath);
        }

        public void Load()
        {
            if (variantsByName != null) return;
            // Voices sharing a sound have the same file list, so it's only decoded once
            Dictionary<List<FilePath>, SoundBuffer[]> variantsByFiles = filesByName.Values.Distinct().ToDictionary(files => files, files => files.Select(LoadSoundBuffer).ToArray());
            variantsByName = filesByName.ToDictionary(pair => pair.Key, pair => variantsByFiles[pair.Value]);
        }

        // Not disposed, since a sound from the last match may still be playing one. Each is freed once nothing plays it
        public void Unload()
        {
            variantsByName = null;
        }

        // Variant choice is purely cosmetic and local, so it uses its own RNG and never the match's netcode safe one.
        // Loads the set if a match didn't, i.e. skin voices turned on mid match
        public SoundBuffer? Get(string name)
        {
            if (!Has(name)) return null;
            Load();
            SoundBuffer[] variants = variantsByName![name];
            return variants[Random.Shared.Next(variants.Length)];
        }

        SoundBuffer LoadSoundBuffer(FilePath filePath)
        {
            AudioFileName.StripVolume(filePath.fileNameNoExt, out float volume);
            try
            {
                return AudioFileVolume.LoadSoundBuffer(filePath.fullPath, volume, levelTo);
            }
            catch (SFML.LoadingFailedException)
            {
                throw new FatalMessageException($"Voice file '{filePath.fullPath}' couldn't be loaded. Only .wav and .ogg files are supported");
            }
        }
    }
}
