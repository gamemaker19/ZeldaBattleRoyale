using SFML.Audio;

namespace Royale2D
{
    public partial class Actor
    {
        public FdPoint pos;    // If collision is on, usually don't change directly, use IncPos or ChangePos instead
        public bool isDestroyed;
        public FdPoint lastPos; // Do not use except in one place that uses it
        public FdPoint deltaPos;
        public WorldSection section;
        public ParentData? parent;

        // Do NOT iterate thru this with foreach, use manual for
        // Do NOT add or remove to this outside the Actor's constructors, or in rare cases right after, if you know call stack was not from a component enumeration
        public List<Component> components = new List<Component>();
        // Kept in step by AddComponent/ResetComponent, for hot collision code where GetComponent's type checks were costly
        public ZComponent? cachedZComponent;

        public WorldSectionLayer baseLayer => section.baseLayer;
        public World world => section.world;
        public Match match => world.match;
        // Shared gameplay RNG, core deterministic gameplay only
        public NetcodeSafeRng rng => match.netcodeSafeRng;

        public Actor(WorldSection section, FdPoint pos, string spriteName = "empty", bool addToSection = true)
        {
            this.pos = pos;
            this.section = section;
            baseSpriteName = spriteName;
            if (Assets.sprites.ContainsKey(spriteName) == false)
            {
                spriteInstance = new SpriteInstance("empty");
            }
            else
            {
                spriteInstance = new SpriteInstance(spriteName);
            }
            if (addToSection)
            {
                section.AddActor(this);
            }
        }

        public static Actor? CreateFromInstance(WorldSection section, Shared.InstanceModel instance)
        {
            int x = instance.pos.x;
            int y = instance.pos.y;

            FdPoint createPos = new FdPoint(x, y);
            if (instance.instanceType == InstanceType.Npc)
            {
                // The map export validates these, so a bad one is only skipped here
                if (NpcProperties.TryParse(instance.properties, out _) is not NpcProperties npcProps) return null;
                if (npcProps.saleItemType is ItemType saleItemType && (!Items.items.ContainsKey(saleItemType) || !Items.CanBePlacedOnMap(section.world.match.settings.gameModeSettings, saleItemType))) return null;

                int price = npcProps.salePrice ?? Npc.GetPrice(npcProps.role, section);
                // Dialog text can use {price} and {item} so it can't go out of sync with what the npc actually sells
                string dialogText = npcProps.dialogText.Replace("{price}", price.ToString());
                if (npcProps.saleItemType is ItemType itemType) dialogText = dialogText.Replace("{item}", Items.items[itemType].name);
                var dialog = new Dialog(dialogText);
                var npc = new Npc(section, createPos, npcProps.spriteName, dialog, npcProps.role, npcProps.stormImmune, npcProps.stormSpriteName ?? NpcProperties.DefaultStormSpriteName, price, npcProps.saleItemType);
                // Hard coded one-off: the light world smithy bros face each other and hammer alternately
                if (instance.name == "RightSmithy" && section.world.map.name == "lightworld")
                {
                    npc.xDir = -1;
                    int halfAnimTime = npc.sprite.frames.Sum(frame => frame.duration) / 2;
                    for (int i = 0; i < halfAnimTime; i++) npc.spriteInstance.Update();
                }
                return npc;
            }
            else if (instance.instanceType == InstanceType.ShopItem)
            {
                if (ShopWares.IsRandomShopItem(instance))
                {
                    // Missing if the shop has more slots than ShopWares has stock
                    if (!section.randomShopWares.TryGetValue(instance, out ShopWare ware))
                    {
                        return null;
                    }
                    return new ShopItem(section, createPos, ware.itemType, ware.price);
                }

                if (ShopItemProperties.TryParse(instance.properties, out _) is not ShopItemProperties shopProps || !Items.items.ContainsKey(shopProps.itemType) || !Items.CanBePlacedOnMap(section.world.match.settings.gameModeSettings, shopProps.itemType)) return null;
                return new ShopItem(section, createPos, shopProps.itemType, shopProps.price);
            }
            else if (instance.instanceType == InstanceType.WorldNumber)
            {
                return new WorldNumber(section, createPos, int.Parse(instance.properties));
            }
            else if (instance.instanceType == InstanceType.MasterSwordWoods)
            {
                // Randomized master swords come from chests and shops instead. With no pedestal, MasterSwordTracker never gets an item,
                // so bots don't seek it, it isn't on the minimap, and found master swords don't grow with kills
                if (!section.world.IsMasterSwordInPedestal()) return null;
                return new MasterSwordPedestal(section, createPos);
            }
            else if (instance.instanceType == InstanceType.Fairy)
            {
                return new Fairy(section, createPos, false);
            }
            else if (instance.instanceType == InstanceType.BigFairy)
            {
                return new BigFairy(section, createPos);
            }
            else if (instance.instanceType == InstanceType.Cucco)
            {
                return new Cucco(section, createPos);
            }
            else if (instance.instanceType == InstanceType.Whirlpool)
            {
                return new Whirlpool(section, createPos, instance.name, instance.properties);
            }
            else if (instance.instanceType == InstanceType.MapSprite)
            {
                return Shared.MapSpriteProperties.TryParse(instance.properties) is Shared.MapSpriteProperties properties ? new MapSprite(section, createPos, properties) : null;
            }
            else if (instance.instanceType == InstanceType.FieldItem)
            {
                if (FieldItemProperties.TryParse(instance.properties, out _) is not FieldItemProperties fieldProps || !Items.items.ContainsKey(fieldProps.itemType) || !Items.CanBePlacedOnMap(section.world.match.settings.gameModeSettings, fieldProps.itemType)) return null;

                // invertedY draws it upside down and stuck in the ground, i.e. a sword
                bool invertedY = fieldProps.invertedY;
                var fi = new FieldItem(section, invertedY ? createPos.AddXY(0, -7) : createPos, new InventoryItem(fieldProps.itemType), FdPoint.Zero, false);
                if (invertedY)
                {
                    fi.DisableComponent<ShadowComponent>();
                    fi.yDir = -1;
                }
                return fi;
            }

            return null;
        }

        public Actor(Actor creator, FdPoint pos, string spriteName, bool addToSection = true) : this(creator.section, pos, spriteName, addToSection)
        {
        }

        public virtual void PreUpdate()
        {
        }

        // Areas this is about to hurt, for bots to stay out of
        public virtual void AddBotDanger(BotDangerZones botDangerZones)
        {
        }

        public virtual void Update()
        {
            // Checked before too, for a sprite changed since the last update, which starts on a frame Update can advance past
            if (spriteInstance.TakeFrameStarted()) PlayFrameEffectPOIs();
            spriteInstance.Update();
            if (spriteInstance.TakeFrameStarted()) PlayFrameEffectPOIs();
            Component.SortComponentsForUpdate(components);
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!component.disabled)
                {
                    component.Update();
                }
            }
        }

        void PlayFrameEffectPOIs()
        {
            Frame frame = spriteInstance.GetCurrentFrame();
            if (!frame.hasEffectPOIs) return;
            foreach (POI poi in frame.POIs)
            {
                if (poi.soundName != null) PlaySound(poi.soundName);
                if (poi.animSpriteName != null)
                {
                    var anim = new Anim(this, pos.AddXY(poi.x * xDir, poi.y), poi.animSpriteName);
                    anim.xDir = xDir;
                }
            }
        }

        public void PostUpdate()
        {
            Component.SortComponentsForUpdate(components);
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!component.disabled)
                {
                    component.PostUpdate();
                }
            }
            if (renderAirborneAbove && GetAirborneHeight() < AirborneRenderAboveEndHeight)
            {
                renderAirborneAbove = false;
            }
            RefreshSprite();
        }

        // Runs once per simulation step right after Update, for visual-only work (particles, fades, other cosmetic timers).
        // Must not change simulation state, since it may use non-netcode-safe randomness
        public virtual void RenderUpdate()
        {
        }

        public virtual void OnActorCollision(ActorCollision collision)
        {
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                component.OnActorCollision(collision);
            }
        }

        public virtual void OnTileCollision(TileCollision collision)
        {
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                component.OnTileCollision(collision);
            }
        }

        public virtual void OnDamageDealt()
        {
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                component.OnDamageDealt();
            }
        }

        // A body hit that dealt nothing, i.e. the victim was invulnerable or allied
        public virtual void OnDamageRejected(Actor victim)
        {
        }

        public virtual bool CanBeHurtBy(Damager damager, Character? attacker)
        {
            return true;
        }

        public virtual void OnDamageReceived(Damager damager, Character? attacker, ActorColliderInstance? attackerAci)
        {
        }

        // Runs ahead of any tile landing behavior, which is skipped if this returns true
        public virtual bool TryInterceptLand()
        {
            return false;
        }

        // Returns whether magic powder changed this into something else
        public virtual bool TryPowderTransform()
        {
            return false;
        }

        public virtual void OnLand()
        {
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                component.OnLand();
            }
        }

        public virtual void OnPositionChanged(FdPoint oldPos, FdPoint newPos)
        {
        }

        public virtual void OnShieldBlock()
        {
        }

        public T? GetComponent<T>(bool includeDisabled = false)
        {
            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                if (!includeDisabled && component.disabled) continue;
                if (component is T t) return t;
            }

            return default;
        }

        // Only call this in constructors, generally. Adding components in Update can cause enumeration errors if it came from a component's Update()
        // In general, if we do not allow adding and removing components on the fly, we can eliminate a whole class of bugs and corner cases
        public T AddComponent<T>(T component, bool disabledOnCreate = false) where T : Component
        {
            for (int i = 0; i < components.Count; i++)
            {
                if (components[i].GetType() == component.GetType())
                {
                    throw new Exception("Component type already exists");
                }
            }
            if (disabledOnCreate)
            {
                component.disabled = true;
            }
            components.Add(component);
            if (component is ZComponent zComponent) cachedZComponent = zComponent;
            return component;
        }

        // Unlike the above if the component already exists, it will be replaced with the new one
        // Use AddComponent in times where double adding is a mistake, to catch errors better
        // If using this, be sure to update the component variable to its return value, if you have one, by leveraging the assignTo variable
        public void ResetComponent<T>(T component, out T assignTo) where T : Component
        {
            for (int i = 0; i < components.Count; i++)
            {
                if (components[i] is T)
                {
                    components[i] = component;
                    if (component is ZComponent zComponent) cachedZComponent = zComponent;
                    assignTo = component;
                    return;
                }
            }

            throw new Exception("Component not found when calling ResetComponent");
        }

        public void EnableComponent<T>() where T : Component
        {
            if (GetComponent<T>(true) is T component)
            {
                component.disabled = false;
            }
        }

        public void DisableComponent<T>() where T : Component
        {
            if (GetComponent<T>(true) is T component)
            {
                component.disabled = true;
            }
        }

        public void DestroySelf(string fadeSprite, string fadeSound = "")
        {
            DestroySelf(() =>
            {
                if (fadeSprite != "")
                {
                    new Anim(this, GetRenderPos(), fadeSprite, new AnimOptions { direction = GetComponent<DirectionComponent>()?.direction, soundName = fadeSound });
                }
            });
        }

        public void DestroySelf(Action? destroyAction = null)
        {
            // This could get called multiple times in a frame, i.e. collision callback loops, so guard against that
            if (isDestroyed)
            {
                //Debugger.Break();
                return;
            }
            isDestroyed = true;

            destroyAction?.Invoke();

            section.RemoveActor(this);

            for (int i = 0; i < components.Count; i++)
            {
                Component component = components[i];
                component.OnDestroy();
            }
        }

        // Set dontPlayIfExists=true and call every frame to essentially loop the sound.
        // An owner ties the sound to it, so SoundManager.StopSounds(owner) can cancel it. For voices, see Character.PlayVoice
        public bool PlaySound(string soundName, bool dontPlayIfExists = false, int throttleFrames = SoundManager.DefaultThrottleFrames, object? owner = null)
        {
            return world.soundManager.AddSound(soundName, this, dontPlayIfExists, throttleFrames, owner);
        }

        public void IncPos(FdPoint amount)
        {
            if (GetComponent<ColliderComponent>() is ColliderComponent cc)
            {
                cc.QueueMove(amount);
            }
            else
            {
                pos += amount;
            }
        }

        public void ChangePos(FdPoint newPos)
        {
            IncPos(newPos - pos);
        }

        public bool MoveToPos(FdPoint destPoint, Fd speed)
        {
            FdPoint amount = pos.DirTo(destPoint).Normalized() * speed;
            pos += amount;
            if (pos.DistanceTo(destPoint) < speed)
            {
                return true;
            }
            return false;
        }

        // Generic (non-Character) section swap for an actor falling through a pit entrance; see Character.ChangeMapSection
        // for the fuller Character-specific version (child re-parenting, music, wide-doorway offset)
        public void FallToLinkedSection(Entrance startEntrance, Entrance endEntrance)
        {
            WorldSection oldSection = section;
            oldSection.RemoveActor(this);
            section = world.sections.First(s => s.name == endEntrance.sectionName);
            IntPoint offset = endEntrance.land ? IntPoint.Zero : Helpers.DirToVec(endEntrance.enterDir) * 18;
            pos = endEntrance.pos + offset.ToFdPoint();
            section.AddActor(this);
        }
    }
}
