namespace TorpediaML.Tests;

public sealed class LogFileTests
{
    [Fact]
    public void Format_puts_the_time_then_the_level_then_the_tag_then_the_message()
    {
        Assert.Equal(
            "09:05:03.042  INFO [TorpediaML] patched the game's mod boot",
            LogFile.Format(new DateTime(2026, 1, 2, 9, 5, 3, 42), " INFO", "TorpediaML", "patched the game's mod boot"));
    }
}
