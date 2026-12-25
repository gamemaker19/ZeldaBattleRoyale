using Royale2D;
using Shared;

namespace Tests;

[TestClass]
public class MusicTests
{
    [TestMethod]
    public void MapSectionDeserializationDefaultsMissingMusicNameToEmptyString()
    {
        const string json = """
        {
            "layers": [
                {
                    "tileGrid": ""
                }
            ],
            "instances": [],
            "zones": []
        }
        """;

        MapSectionModel model = JsonHelpers.DeserializeJson<MapSectionModel>(json);

        Assert.AreEqual("", model.defaultMusicName);
    }

    [TestMethod]
    public void MusicInstanceTreatsNullMusicNameAsNoMusic()
    {
        MusicInstance musicInstance = new()
        {
            rawMusicName = "overworld",
            musicName = "overworld"
        };

        musicInstance.ChangeMusic(null!, 1);

        Assert.AreEqual("", musicInstance.rawMusicName);
        Assert.AreEqual("", musicInstance.musicName);
        Assert.IsNull(musicInstance.music);
    }

    [TestMethod]
    public void MusicInstanceTreatsEmptyMusicNameAsNoMusic()
    {
        MusicInstance musicInstance = new()
        {
            rawMusicName = "overworld",
            musicName = "overworld"
        };

        musicInstance.ChangeMusic("", 1);

        Assert.AreEqual("", musicInstance.rawMusicName);
        Assert.AreEqual("", musicInstance.musicName);
        Assert.IsNull(musicInstance.music);
    }
}
