using Royale2D;

namespace Tests;

[TestClass]
public class NpcStormFormTests
{
    [TestMethod]
    // moonPearl hideStorm covered immune  -> monster usable
    // Storm immune NPCs never change
    [DataRow(false, false, false, true, false, true)]
    [DataRow(false, false, true, true, false, true)]
    [DataRow(false, true, false, true, false, true)]
    [DataRow(false, true, true, true, false, true)]
    [DataRow(true, false, false, true, false, true)]
    [DataRow(true, false, true, true, false, true)]
    [DataRow(true, true, false, true, false, true)]
    [DataRow(true, true, true, true, false, true)]
    // Moon pearl mode: monsters everywhere, but still usable
    [DataRow(true, false, false, false, true, true)]
    [DataRow(true, false, true, false, true, true)]
    [DataRow(true, true, false, false, true, true)]
    [DataRow(true, true, true, false, true, true)]
    // Natively dark map (Dark World) without moon pearl mode: monsters everywhere, but still usable
    [DataRow(false, true, false, false, true, true)]
    [DataRow(false, true, true, false, true, true)]
    // Standard storm: monsters only inside it, and unusable there
    [DataRow(false, false, false, false, false, true)]
    [DataRow(false, false, true, false, true, false)]
    public void GetStormForm(bool isMoonPearlMode, bool hideStormInMoonPearlMode, bool isCoveredByStorm, bool isStormImmune, bool expectedIsMonster, bool expectedIsUsable)
    {
        NpcStormForm form = Npc.GetStormForm(isMoonPearlMode, hideStormInMoonPearlMode, isCoveredByStorm, isStormImmune);

        Assert.AreEqual(expectedIsMonster, form.isMonster, "isMonster");
        Assert.AreEqual(expectedIsUsable, form.isUsable, "isUsable");
    }
}
