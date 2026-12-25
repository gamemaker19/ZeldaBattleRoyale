namespace Royale2D
{
    // In the menu's tab order
    public enum VoiceCommandGroup
    {
        Movement,
        Needs,
        Combat,
    }

    // Synced as Control.VoiceCommand's argument, so values must stay stable within a match
    public enum VoiceCommandType
    {
        NeedArrows,
        NeedRupees,
        NeedWeapon,
        NeedHeartPiece,
        NeedHealing,
        NeedMagic,
        Regroup,
        GoUp,
        GoDown,
        GoLeft,
        GoRight,
        Incoming,
        Help,
        EnemyUp,
        EnemyDown,
        EnemyLeft,
        EnemyRight,
    }

    // A skin voices a command with a file named voiceName in its voices folder, i.e. "need arrows.wav"
    public record VoiceCommand(VoiceCommandType type, VoiceCommandGroup group, string text, string voiceName);

    public static class VoiceCommands
    {
        // Indexed by VoiceCommandType, in each group's menu order
        public static readonly VoiceCommand[] all =
        [
            new(VoiceCommandType.NeedArrows, VoiceCommandGroup.Needs, "Need arrows", "need arrows"),
            new(VoiceCommandType.NeedRupees, VoiceCommandGroup.Needs, "Need rupees", "need rupees"),
            new(VoiceCommandType.NeedWeapon, VoiceCommandGroup.Needs, "Need a weapon", "need weapon"),
            new(VoiceCommandType.NeedHeartPiece, VoiceCommandGroup.Needs, "Need a heart piece", "need heart piece"),
            new(VoiceCommandType.NeedHealing, VoiceCommandGroup.Needs, "Need healing", "need healing"),
            new(VoiceCommandType.NeedMagic, VoiceCommandGroup.Needs, "Need magic", "need magic"),
            new(VoiceCommandType.Regroup, VoiceCommandGroup.Movement, "Regroup!", "regroup"),
            new(VoiceCommandType.GoUp, VoiceCommandGroup.Movement, "Go up", "go up"),
            new(VoiceCommandType.GoDown, VoiceCommandGroup.Movement, "Go down", "go down"),
            new(VoiceCommandType.GoLeft, VoiceCommandGroup.Movement, "Go left", "go left"),
            new(VoiceCommandType.GoRight, VoiceCommandGroup.Movement, "Go right", "go right"),
            new(VoiceCommandType.Incoming, VoiceCommandGroup.Combat, "Incoming!", "incoming"),
            new(VoiceCommandType.Help, VoiceCommandGroup.Combat, "Help!", "help"),
            new(VoiceCommandType.EnemyUp, VoiceCommandGroup.Combat, "Enemy forward", "enemy up"),
            new(VoiceCommandType.EnemyDown, VoiceCommandGroup.Combat, "Enemy below", "enemy down"),
            new(VoiceCommandType.EnemyLeft, VoiceCommandGroup.Combat, "Enemy left", "enemy left"),
            new(VoiceCommandType.EnemyRight, VoiceCommandGroup.Combat, "Enemy right", "enemy right"),
        ];

        static readonly VoiceCommand[][] byGroup = Enum.GetValues<VoiceCommandGroup>()
            .Select(group => all.Where(command => command.group == group).ToArray())
            .ToArray();

        // Null for an argument that isn't a command
        public static VoiceCommand? Get(int type)
        {
            return type >= 0 && type < all.Length ? all[type] : null;
        }

        public static VoiceCommand[] GetGroup(VoiceCommandGroup group)
        {
            return byGroup[(int)group];
        }

        public static string GetGroupName(VoiceCommandGroup group)
        {
            return group switch
            {
                VoiceCommandGroup.Needs => "Needs",
                VoiceCommandGroup.Movement => "Nav",
                _ => "Combat",
            };
        }
    }
}
