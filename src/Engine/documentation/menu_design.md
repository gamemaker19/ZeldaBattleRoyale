# Menu design

The design language menus follow. This isn't an exhaustive list: when in doubt, look at how existing menus behave (`Menu.cs` and `Menu/Menus/`), which should show the patterns implicitly.

Keys below are the default keyboard bindings, but code always refers to the controls (`Control.MenuBack` etc.), never the keys.

## Save, discard and back

A screen that edits settings, options, etc. saves and goes back on menu back (Z), and discards and goes back on menu select tertiary (D), asking to confirm first if anything changed. Use `EnableSaveDiscard` and `Menu.SaveDiscardFooter` for this rather than rolling your own.

Menu select primary (X) should **not** be the thing that saves, since it's needed for actions within the menu like entering submenus, binding keys, etc.

Exceptions: the skins menu and the spawn item grid use X to pick. The other buttons have their own uses there (favorite, sort), and X feels right as the select button when choosing one thing from a grid.

## Commitment actions

An action that starts the match or makes a similar commitment uses menu start (Enter), shown with `SetStartPrompt` in the gray box above the footer, i.e. `Enter: Start` in the create match menu.

## Footer and help text

- The footer lists the menu's controls, i.e. `X: Select, Z: Back`. Write them with the `Control` constants so they show the player's actual bindings.
- Errors from an action go in a temporary footer with `ShowTemporaryFooterError`, which also plays the error sound.
- Longer explanations of an option go in its `helpText`, shown in a gray box above the footer while it's highlighted, not in the footer.
- Don't give a new option `helpText` if no other option on that menu screen has any.

## Sounds

- `cursor` when the cursor moves.
- `error` when an action is refused.
- `sword shine 1` when a match or replay starts.

## No options or controls online

The in-game menu only offers Options and Controls offline (and in replays). Online they cause too many corner cases:
- The menu button can close the in-game menu in the middle of a change. Offline, where the menu pauses the match, this is blocked.
- If the host recreates the match while you're in the middle of changing something, your progress is wiped.

Offline keeps them as a compromise, for faster iteration while testing.
