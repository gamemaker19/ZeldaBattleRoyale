Guidelines for writing the user facing website pages in docs/ (Basics, item guides, map features, etc). These pages are read by players, not developers, so they describe how the game plays rather than how the code works. Follow these patterns when adding or editing a page.

docs/editor/ is the editor Help Guide, a self-contained subsite with its own styles.css and nav.js that's also bundled with the editors and opened from disk. These guidelines don't apply to it, and it must never link or load files outside docs/editor/, which the bundle doesn't have. See src/Editor/readme.md. Links from the main site into it go in a <span class="web-only">.

Offline copy - the main site (minus docs/editor/) is also bundled with the game builds and opened from disk. When opened from file://, site.js shows a notice linking the online site, removes .web-only elements, and replaces each .downloads button row with a link to the online page. So put anything that needs the internet or files outside the bundle (embeds, links into docs/editor/) in a .web-only element, and word text around download buttons so it still reads right without them (i.e. no "here is the download link"). Opening a page from disk previews it. To see the online version from disk instead, add ?online=1 to the page's URL (it stays on while browsing that tab, until ?online=0).

----------------------------------------------------------------

Avoid phrasing things in numerically precise and absolute terms, especially in more detailed, opinionated strategy sections. Reduce instances of these to only places necessary, such as damage sections. These can get out of date with balance changes. Prefer ambiguity.
  - Bad: swing your sword twice to put out fire. Good: sword swings can out fire.
  - Bad: Only a hammer or bomb blast can shatter frozen enemies. Good: Frozen enemies are only vulnerable to a few attacks, such as a hammer, bomb blast...
  - Bad: rolls miss only in the middle. Good: rolls make you able to dodge attacks.

Links to other pages - link the first mention of a page's subject (an item, map feature, etc) in each section, not just the first on the page. Readers land mid-page through section links (i.e. map_features.html#upgrade-fountain) and scan sections like "Checks and counters" on their own, so a link earlier on the page may never have been seen.
  - A section is a heading's content (an h2 or h3 and everything under it, or an item variant block on a multi-item page)
  - Don't link the same thing twice in one section, and never twice in one bullet or paragraph
  - Don't link to the page you're on, i.e. Magic Powder's page doesn't link Magic Powder. Mentions of something elsewhere on the same page (i.e. another variant on a multi-item page) don't need a link, though one is fine if it helps
  - Put the link on the name itself, not on a description or "here"
  - Don't link a name that's only part of a longer one, i.e. "Moon Pearl" in "Moon Pearl Mode" or "Bombs" in "Super Bombs"

Rarity colors - rarity tiers are colored consistently everywhere (very common green, common blue, uncommon red, rare purple, very rare orange), with the colors defined once in styles.css (.rarity-*).
  - Item stat blocks and item index cards color themselves: set data-rarity (i.e. data-rarity="Rare (randomized)") and site.js colors the tier, or adds the colored dot on cards. Don't wrap these in spans
  - In prose, wrap the tier word by hand: <span class="rarity-very-rare">very rare</span>
  - Only color a word when it names a rarity tier, i.e. "It's a rare chest item" or shop prices by rarity. Leave everyday uses plain, i.e. "the most common culprit"
  - Keep it accurate: a colored tier is a claim about the item's actual default rarity, so casual phrasing like "nets are very common" stays plain unless it matches the tier
  - Don't restate an item's rarity in prose when its stat block already shows it (i.e. "It's a rare chest item." bullets). Keep the rest of such a sentence, like being an upgrade at a fountain or the cheapest potion in shops
  - Lowercase in a sentence ("a <span class="rarity-rare">rare</span> chest item"). Title case when naming the Item Switch setting values ("Very Rare")

File paths and commands - wrap literal file names, folder names, paths, extensions and commands in <code>, which styles.css draws as a gold monospace chip. These are things players type or look for on disk, so they should stand out from prose.
  - i.e. <code>options.txt</code>, the <code>replays</code> folder, <code>custom_assets/skins</code>, <code>.ogg</code>, <code>chmod +x ZBR</code>
  - Descriptive references stay plain: "your save folder", "the game folder", "your Documents folder"
  - Paths use forward slashes and are relative to a folder the page already explained, usually the save folder
  - Keys use <kbd> instead, or a control token (see below)

Controls - write gameplay controls as tokens named by their default key, and site.js fills in the wording: "Press [X] to lift a bush" shows as "Press the action key (X by default) to lift a bush".
  - Gameplay tokens: [X] action, [ROLL] roll (named for the control, since it shares X with action by default), [C] attack, [Z] item, [A] previous item, [S] next item, [D] toss, [TAB] map, [ESC] menu, [T] team chat, [Y] all chat. The full list is gameplayControls in site.js
  - The token includes "the", and is capitalized at the start of a sentence, so write "press [Z]", "hold [C]", "[C] swings your sword"
  - Only the first of each token on a page shows the default key, so don't write the key yourself
  - Menu controls (navigating menus, which have their own bindings) use [MENU_X], [MENU_C], etc, which show as just the key
  - Unknown bracketed text like [OPT] is left alone, as is anything inside <code> or <pre>
  - Reference tables of keys, like the Basics page's default controls table, keep literal <kbd> keys
  - Tokens are named after the current defaults (Bindings.cs). If a default ever changes, update site.js; the token's name then no longer matches its key, which is fine but worth knowing

Helpless form - don't call the helpless state from the Twilight, Magic Powder, Quake, etc a "bunny". Most skins aren't a bunny in that form, only the default one is. Use the same wording as the game's own tips:
  - "helpless form" for the state, and "transform" for causing it, i.e. "the Twilight turns you into a helpless form", "while you're transformed", "transformed foes"
  - It's fine to note "(a bunny on the default skin)" where the state is first explained, currently the Moon Pearl and Magic Powder pages. Don't repeat it elsewhere
  - Sprite and skin terms in the modding docs, like a skin's bunny colors, can keep the name, since they name the asset rather than the state

Preset viewer - presets.html shows a preset file's settings using tables in preset_viewer.js that copy the game's item names, Item Switch order, default rarities, pickups and setting defaults. Update them when any of those change in the game. Its Download Image button draws the icons from a copy of item_icons.png embedded in preset_viewer.js (a canvas that draws an image from disk can't be saved in the offline copy), so re-embed it when the icons change.

Custom settings and presets - adding, removing, renaming, showing or hiding a Custom Settings option, or anything else a preset file saves, needs the site updated in the same change: the option's description on How to Play (Custom Settings section) and the Preset viewer's tables in preset_viewer.js.

Item card summaries - each item's one-line summary on the Items index (items.html) is also its in-game description in the inventory menu (Items.SetDescriptions in the engine). Keep the two in sync when changing either, and keep them short, since the game shows them in a 3-line box.
