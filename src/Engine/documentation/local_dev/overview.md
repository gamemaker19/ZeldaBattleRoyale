One of my philosophies in game dev (and software in general) is the ability to quickly jump to any test scenario you can dream of when you launch the game in debug. This saves vast amount of time, compounding over the project's development lifecycle, when testing and validating changes. To this end, there is the concept of a `Debug.cs` class. It's only built in debug builds and has a bunch of overrideable fields that if set, change how a lot of the code works to quickly facilitate testing.

This is quite a sophisticated system, allowing for manual overrides, launching the game with certain environment variables set to test e2e scenarios quickly, having ai agents do this and read the output, support for launching child windows/processes, and more.

The simplest way to start out locally: go to `AdHocDebugScenario.cs` and modify it to suit your local testing needs. Then Ctrl+F5 will launch you to whatever you need to test quickly.

To further streamline local dev speed, I observed many groups of Debug.cs settings are common to many testing scenarios, so there's a whole "tier" system of presets you can chain:

`AdHocDebugScenarios.cs` - methods here are meant to be highly specific and custom, not to be reused.
`SpecificDebugScenarios.cs` - methods here are specific scenarios worth keeping around for future revisiting, but not standard enough to go into TemplateDebugScenarios
`TemplateDebugScenarios.cs` - stuff here that is proven to be re-usable. The bar should be high. If unsure, put it in the Specific tier.

You can adopt an "abstract-on-demand" mindset here: start at the adhoc tier. If the scenario needs to be tested again, put it in Specific. If multiple scenarios need the block, put it in Template.

Tip - in map editor, you can copy the selected tile coordinates + map section to clipboard, and paste them in SetQuickStartFromCsv() calls to quickly jump to that location on startup. You can also press F5 to save a spot to disk and F7 to jump to that spot in the same session or subsequent sessions.

There's also a DevConsole you can use to type in commands (currently uses game chat) and many hotkeys you can press to quickly trigger things, giving you a lot of flexibility here.