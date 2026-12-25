namespace Royale2D
{
    public class Entrance
    {
        // Each entrance is uniquely identified by its entranceId + sectionName (there will always be 2 entrances with the same entranceId, one in both the corresponding sections)
        public string entranceId;
        public string sectionName;

        public FdPoint pos;
        public Direction enterDir;
        public bool fall = false;
        public bool land = false;
        public bool noMusicChange = false;
        // Tagged in the map editor. On the main section, master sword rushers aim their battle bus landing near it
        public bool leadsToMasterSword;
        public bool useOffset;
        // Tagged in the map editor. Going through this entrance drops you at the linked entrance's center instead of keeping your offset
        // along this one, for when the linked side's opening is narrower (i.e. under a bridge) and the offset would land you in a wall
        public bool centerExit;
        public Entrance? linkedEntrance;
        public IntRect worldRect;
        public GridRect? indoorMappingRect;
        
        public Entrance(string entranceId, string sectionName, IntPoint pos, Direction enterDir, bool fall, bool land, int width, int height)
        {
            this.entranceId = entranceId;
            this.sectionName = sectionName;
            this.pos = pos.ToFdPoint();
            this.enterDir = enterDir;
            this.fall = fall;
            this.land = land;
            this.useOffset = width > 16 || height > 16;
            worldRect = IntRect.CreateWHCentered(pos.x, pos.y, width, height);
        }

        public void Enter(Character character)
        {
            if (land)
            {
                return;
            }

            // Otherwise a damaging ring would arrive already overlapping whoever stands at the other side
            if (PlaytestFlags.BryanaRingDamagesEnemies) character.RemoveBryanaRing();
            character.ChangeMapSection(this, linkedEntrance!);
        }
    }
}
