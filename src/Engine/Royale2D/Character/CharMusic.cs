namespace Royale2D
{
    public class CharMusic
    {
        public Character character;
        public string baseMusicName;
        public string musicZoneName = "";
        public int warningMusicTime;
        // A bit longer than the track
        const int TriforceMusicFrames = 360;
        int triforceMusicTime;
        bool hearsMasterSwordPull => character.world.masterSwordPedestal is { isPulling: true } pedestal && pedestal.IsPullMusicSection(character.section);
        // The main character's, since a dead winner spectating a teammate still won
        bool isVictory => character.world.gameMode.IsPresentedWinner(character.world.mainCharacter);
        // Whether the last music played came from where the char is (section, woods, music zone or the master sword pull section)
        bool lastMusicWasLocationMusic;
        bool lastMusicWasPull;

        public CharMusic(Character character, string initialMusicName)
        {
            this.character = character;
            baseMusicName = initialMusicName ?? "";
        }

        // NOTE: stuff that calls MusicManager should NOT be here, but in UpdateSpecChar() instead. Each CharMusic is independent and runs on its own behind the scenes,
        // even if not being played, so if the controlled/spec'd char changes, so would the global MusicManager music to correspond to the character's unique CharMusic
        public void Update()
        {
            if (warningMusicTime > 0)
            {
                warningMusicTime--;
            }
            if (triforceMusicTime > 0) triforceMusicTime--;
            musicZoneName = GetMusicZoneName();
        }

        public void UpdateSpecChar()
        {
            string musicToPlay = GetMusicToPlay(out bool isSectionOrZoneMusic);
            // Only fade when moving between sections/music zones. Jingles, bunny music, etc. cut in right away, as does the music
            // after a finished pull, to line up with the pull's end
            bool pullEnded = lastMusicWasPull && character.world.masterSwordPedestal?.isPulling != true;
            // Walking in on or spectating a pull midway joins its music where the puller hears it
            float startSeconds = musicToPlay == "master_sword" ? (character.world.masterSwordPedestal?.puller?.charState.time ?? 0) / 60f : 0;
            MusicManager.main.ChangeMusic(musicToPlay, isSectionOrZoneMusic && lastMusicWasLocationMusic && !pullEnded, startSeconds);
            lastMusicWasLocationMusic = isSectionOrZoneMusic || hearsMasterSwordPull;
            lastMusicWasPull = hearsMasterSwordPull;
            MusicManager.main.ChangeOverlayMusic(GetOverlayMusicToPlay());
        }

        public string GetMusicZoneName()
        {
            return GetMusicZoneName(character.section, character.pos.x.intVal, character.pos.y.intVal);
        }

        public static string GetMusicZoneName(WorldSection section, int x, int y)
        {
            foreach (PixelZone musicZone in section.musicChangeZones)
            {
                if (x >= musicZone.rect.x1 && x <= musicZone.rect.x2 && y >= musicZone.rect.y1 && y <= musicZone.rect.y2)
                {
                    return musicZone.name ?? "";
                }
            }
            return "";
        }

        // The music free look falls back to outside music zones: what was playing when it started, minus any music zone it started in
        public string GetFreeLookBaseMusic(out bool isSectionMusic)
        {
            string music = GetMusicWithoutTriforce(out isSectionMusic);
            if (isSectionMusic && music != "" && music == musicZoneName) return baseMusicName;
            return music;
        }

        public void UpdateFreeLookMusic()
        {
            if (triforceMusicTime > 0)
            {
                MusicManager.main.ChangeMusic("triforce");
                return;
            }
            World world = character.world;
            string zoneMusic = world.freeLookBaseIsSectionMusic ? GetMusicZoneName(world.freeLookSection, (int)world.freeLookPos.x, (int)world.freeLookPos.y) : "";
            MusicManager.main.ChangeMusic(zoneMusic != "" ? zoneMusic : world.freeLookBaseMusic, fadeOut: true);
        }

        public void SetWarningMusic()
        {
            warningMusicTime = 220;
        }

        public void SetTriforceMusic()
        {
            triforceMusicTime = TriforceMusicFrames;
        }

        public string GetMusicToPlay(out bool isSectionOrZoneMusic)
        {
            isSectionOrZoneMusic = false;
            if (triforceMusicTime > 0 && !isVictory) return "triforce";
            return GetMusicWithoutTriforce(out isSectionOrZoneMusic);
        }

        string GetMusicWithoutTriforce(out bool isSectionOrZoneMusic)
        {
            isSectionOrZoneMusic = false;
            if (isVictory) return "victory";
            MasterSwordPedestal? masterSword = character.world.masterSwordPedestal;
            if (hearsMasterSwordPull) return "master_sword";
            if (character.section.IsWoods())
            {
                isSectionOrZoneMusic = true;
                if (masterSword?.isPulled == true || !character.world.IsMasterSwordInPedestal()) return "overworld";
                else return "lost_woods";
            }
            if (character.bunnyComponent.bunnyTime > 0) return "bunny";
            isSectionOrZoneMusic = true;
            if (!string.IsNullOrEmpty(musicZoneName)) return musicZoneName;
            return baseMusicName ?? "";
        }

        public string GetOverlayMusicToPlay()
        {
            if (warningMusicTime > 0) return "warning";
            return "";
        }
    }
}
