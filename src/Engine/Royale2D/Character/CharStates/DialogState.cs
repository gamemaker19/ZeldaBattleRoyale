using Shared;

namespace Royale2D
{
    public class DialogState : CharState
    {
        public const int FortuneRevealedStormPhase = 3;

        // How maps write an offer's controls, by their default keys
        const string MapYesNoText = "X: Yes, C: No";
        const string YesNoText = $"{Control.Action}: Yes, {Control.Attack}: No";

        public List<string> pages;
        public int pageNum;
        // Whose offer is still to be answered once the pages run out. Cleared after, so pages added by the answer just end the dialog
        NpcRole pendingRole;
        bool paidFortuneTeller;
        DialogSourceComponent? dialogSourceComponent;
        
        public string? fullLine1;
        public string? fullLine2;
        public string? fullLine3;

        int line1Progress;
        int line2Progress;
        int line3Progress;

        public string line1 => GetShownText(fullLine1, line1Progress);
        public string line2 => GetShownText(fullLine2, line2Progress);
        public string line3 => GetShownText(fullLine3, line3Progress);
        bool isPageFullyShown => line1Progress >= (fullLine1?.Length ?? 0) && line2Progress >= (fullLine2?.Length ?? 0) && line3Progress >= (fullLine3?.Length ?? 0);
        Actor? dialogSourceActor => dialogSourceComponent?.actor;

        public DialogState(Character character, Dialog dialog, DialogSourceComponent? dialogSourceComponent) : base(character)
        {
            baseSpriteName = "char_idle";
            keepsCape = true;
            canTransitionToWinState = true;
            this.dialogSourceComponent = dialogSourceComponent;
            Npc? npc = dialogSourceActor as Npc;
            if (npc?.GetUnavailableOfferText(character) is string unavailableText)
            {
                pages = Dialog.Paginate(unavailableText);
                pendingRole = NpcRole.none;
            }
            else
            {
                pages = new List<string>(dialog.pages);
                pendingRole = npc?.role ?? NpcRole.none;
            }
            canEnterAsBunny = true;

            NextPage();
            enterVoiceSound = "talk";
        }

        public override void Update()
        {
            base.Update();

            // The storm can turn it into a monster mid-dialog, which can't be talked to or paid
            if (dialogSourceActor is Npc { isTalkable: false })
            {
                ChangeState(new IdleState(character));
                return;
            }

            if (!isPageFullyShown)
            {
                if (fullLine1 != null && line1Progress < fullLine1.Length) line1Progress++;
                else if (fullLine2 != null && line2Progress < fullLine2.Length) line2Progress++;
                else line3Progress++;
            }
            else
            {
                if (input.IsPressed(Control.Action))
                {
                    OnPageRead();
                    pageNum++;
                    line1Progress = 0;
                    line2Progress = 0;
                    line3Progress = 0;
                    if (pageNum >= pages.Count)
                    {
                        OnPagesFinished();
                    }
                    else
                    {
                        NextPage();
                    }
                }
            }

            
            if (input.IsPressed(Control.Attack))
            {
                if (isPageFullyShown) OnPageRead();
                ChangeState(new IdleState(character));
            }
        }

        // Once per page, when the player turns or closes it with its text fully shown. Getting knocked out of the dialog doesn't count
        protected virtual void OnPageRead()
        {
        }

        void OnPagesFinished()
        {
            NpcRole role = pendingRole;
            pendingRole = NpcRole.none;
            Npc? npc = dialogSourceActor as Npc;
            int price = npc?.price ?? 0;

            switch (role)
            {
                case NpcRole.itemSalesman:
                    var boughtItem = new InventoryItem(npc!.saleItemType!.Value);
                    bool isBottled = boughtItem.item.itemToBecome == ItemType.emptyBottle;
                    int bottleSlot = isBottled ? character.inventory.GetFirstItemSlot(ItemType.emptyBottle) : -1;
                    if (isBottled && bottleSlot == -1)
                    {
                        if (character.IsMainChar()) Game.PlaySound("error");
                        pages.AddRange(Dialog.Paginate("You need an empty bottle!"));
                        NextPage();
                    }
                    else if (TryPay(price))
                    {
                        boughtItem.bundledArrows = boughtItem.item.chestArrows;
                        // No room, so it's tossed out in front of the salesman instead
                        if (!character.inventory.CollectItem(boughtItem, bottleSlot))
                        {
                            character.PlaySound("throw");
                            // The buyer faces the salesman, so the opposite way is toward them
                            new FieldItem(character, npc.pos, boughtItem, Helpers.DirToFdVec(character.dir) * -1, true);
                        }
                        ChangeState(new IdleState(character));
                    }
                    break;
                case NpcRole.fortuneTeller:
                    // The storm can reach the revealed circle during the dialog, which leaves nothing to pay for
                    if (npc!.GetUnavailableOfferText(character) is string unavailableText)
                    {
                        pages.AddRange(Dialog.Paginate(unavailableText));
                        NextPage();
                    }
                    else if (TryPay(price))
                    {
                        paidFortuneTeller = true;
                        character.boughtFortune = true;
                        if (character.world.moonPearlSpawner is MoonPearlSpawner spawner)
                        {
                            character.fortunePearlStartIndex = spawner.RevealFortunePearls();
                            pages.AddRange(Dialog.Paginate("Hocus pocus! I have marked\nyour map where the next\nthree moon pearls will fall."));
                        }
                        else
                        {
                            pages.AddRange(Dialog.Paginate("Hocus pocus! I have marked\nthe spot on your map where\nthe Twilight will shrink."));
                        }
                        pages.AddRange(Dialog.Paginate("I hope you will be healthy.\nYeehah ha hah!"));
                        NextPage();
                    }
                    break;
                case NpcRole.itemSlotFairy:
                    if (TryPay(price,"You don't have enough rupees.."))
                    {
                        character.inventory.UnlockPassiveSlot();
                        character.PlaySound("item get 1");
                        ChangeState(new IdleState(character));
                    }
                    break;
                case NpcRole.smithy:
                    // The master sword can grow on its own during the dialog, which leaves nothing to pay for
                    if (!character.inventory.CanUpgradeSword())
                    {
                        ChangeState(new IdleState(character));
                    }
                    else if (TryPay(price))
                    {
                        character.inventory.UpgradeSword();
                        ChangeState(new IdleState(character));
                    }
                    break;
                case NpcRole.shootingGallery:
                    ShootingGallery gallery = dialogSourceActor!.section.shootingGallery!;
                    // Another player can start a round during the dialog, which leaves nothing to pay for
                    if (gallery.isRunning)
                    {
                        ChangeState(new IdleState(character));
                    }
                    else if (TryPay(price))
                    {
                        gallery.Start();
                        if (character.arrows.value < ShootingGallery.ArrowsGiven) character.arrows.AddImmediate(ShootingGallery.ArrowsGiven - character.arrows.value);
                        ChangeState(new IdleState(character));
                    }
                    break;
                default:
                    if (paidFortuneTeller)
                    {
                        character.health.FillMax();
                        character.magic.FillMax();
                    }
                    ChangeState(new IdleState(character));
                    break;
            }
        }

        // Not being able to afford it adds a page saying so
        bool TryPay(int price, string notEnoughRupeesMessage = "You don't have enough rupees!")
        {
            if (character.rupees.value < price)
            {
                if (character.IsMainChar()) Game.PlaySound("error");
                pages.AddRange(Dialog.Paginate(notEnoughRupeesMessage));
                NextPage();
                return false;
            }

            character.rupees.DeductOverTime(price);
            return true;
        }

        // The player's own keys are only swapped in for display. The pages and progress are synced, so they can't depend on local bindings
        static string GetShownText(string? fullLine, int progress)
        {
            if (string.IsNullOrEmpty(fullLine)) return "";
            string text = fullLine.Replace(MapYesNoText, Game.input.GetInputText(YesNoText));
            return text.Substring(0, text.Length * progress / fullLine.Length);
        }

        public void NextPage()
        {
            fullLine1 = pages[pageNum].Split('\n').SafeGet(0);
            fullLine2 = pages[pageNum].Split('\n').SafeGet(1);
            fullLine3 = pages[pageNum].Split('\n').SafeGet(2);
        }
    }
}
