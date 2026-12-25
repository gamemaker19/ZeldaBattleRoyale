using Shared;

namespace Royale2D
{
    public class GameMode
    {
        public World world;
        // Lets the final death explosion play out before the victory music, pose and HUD kick in
        const int WinPresentationDelay = 31;

        public List<Character> winners = new List<Character>();
        public int winTime;
        // World frame the leave option first showed on. Replays end here, so time spent idling on the victory screen isn't saved
        public int? showOverLeaveFrameNum;
        readonly NoAllocList<Character> livingCharacters = new();
        readonly NoAllocList<Character> winnerResults = new();

        public List<Character> characters => world.characters;

        public GameMode(World world)
        {
            this.world = world;
        }

        public void Update()
        {
            if (winners.Count == 0)
            {
                GetWinners(winners);
            }
            else
            {
                winTime++;
                if (showOverLeaveFrameNum == null && ShowOverLeave()) showOverLeaveFrameNum = world.frameNum;
            }
        }

        public NoAllocList<Character>.Context GetWinners()
        {
            var context = winnerResults.Use();
            try
            {
                GetWinners(context.list);
                return context;
            }
            catch
            {
                context.Dispose();
                throw;
            }
        }

        // Debug builds can start a team match with only one team, which shouldn't end right away
        bool IsSingleTeam()
        {
            for (int i = 1; i < characters.Count; i++)
            {
                if (characters[i].alliance != characters[0].alliance) return false;
            }
            return true;
        }

        private void GetWinners(List<Character> output)
        {
            using var livingCharactersContext = livingCharacters.Use();
            List<Character> livingCharactersResults = livingCharactersContext.list;
            output.Clear();

            if (characters.Count < 2) return;

            livingCharactersResults.Clear();
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character.IsCompeting())
                {
                    livingCharactersResults.Add(character);
                }
            }

            if (world.match.settings.isTeams)
            {
                if (livingCharactersResults.Count == 0 || (Debug.IsDebugBuild && IsSingleTeam()))
                {
                    return;
                }

                int winningAlliance = livingCharactersResults[0].alliance;
                for (int i = 1; i < livingCharactersResults.Count; i++)
                {
                    if (livingCharactersResults[i].alliance != winningAlliance)
                    {
                        return;
                    }
                }

                for (int i = 0; i < livingCharactersResults.Count; i++)
                {
                    output.Add(livingCharactersResults[i]);
                }
                return;
            }

            if (livingCharactersResults.Count == 1)
            {
                output.Add(livingCharactersResults[0]);
            }
        }

        public bool IsOver()
        {
            return winners.Count > 0;
        }

        public bool IsWinPresented()
        {
            return IsOver() && winTime >= WinPresentationDelay;
        }

        public bool IsPresentedWinner(Character? character)
        {
            return IsWinPresented() && IsWinner(character);
        }

        public bool IsWinner(Character? character)
        {
            if (character == null) return false;
            if (world.match.settings.isTeams && winners.Count > 0)
            {
                return character.alliance == winners[0].alliance;
            }

            for (int i = 0; i < winners.Count; i++)
            {
                if (winners[i] == character)
                {
                    return true;
                }
            }

            return false;
        }

        // In teams, a team's place is settled when its last member dies, so teammates who died earlier take it on then
        public void SetPlace(Character character)
        {
            character.place = GetPlace(character);
            if (!world.match.settings.isTeams || !IsPlaceSettled(character)) return;

            for (int i = 0; i < characters.Count; i++)
            {
                if (characters[i].alliance == character.alliance) characters[i].place = character.place;
            }
        }

        // False in teams while a teammate is still competing, since the team's place isn't known until they're all out
        public bool IsPlaceSettled(Character character)
        {
            if (!world.match.settings.isTeams) return true;
            for (int i = 0; i < characters.Count; i++)
            {
                Character ally = characters[i];
                if (ally != character && ally.alliance == character.alliance && ally.IsCompeting()) return false;
            }
            return true;
        }

        int GetPlace(Character character)
        {
            if (world.match.settings.isTeams)
            {
                int alliancesAlive = 0;
                for (int i = 0; i < characters.Count; i++)
                {
                    Character candidate = characters[i];
                    if (!candidate.IsCompeting() || candidate.alliance == character.alliance)
                    {
                        continue;
                    }

                    bool allianceAlreadyCounted = false;
                    for (int j = 0; j < i; j++)
                    {
                        Character previous = characters[j];
                        if (previous.IsCompeting() && previous != character && previous.alliance == candidate.alliance)
                        {
                            allianceAlreadyCounted = true;
                            break;
                        }
                    }

                    if (!allianceAlreadyCounted)
                    {
                        alliancesAlive++;
                    }
                }

                return alliancesAlive + 1;
            }

            int charsAlive = 0;
            for (int i = 0; i < characters.Count; i++)
            {
                Character candidate = characters[i];
                if (candidate.IsCompeting() && candidate != character)
                {
                    charsAlive++;
                }
            }

            return charsAlive + 1;
        }

        public int GetCharactersLeft()
        {
            int charsAlive = 0;
            for (int i = 0; i < characters.Count; i++)
            {
                if (characters[i].IsCompeting())
                {
                    charsAlive++;
                }
            }

            return charsAlive;
        }

        public bool IsOverTransition()
        {
            return IsOver() && !ShowOverLeave();
        }

        public bool ShowOverLeave()
        {
            return winTime > WinPresentationDelay + 442;
        }
    }
}
