namespace Quartermaster.Tests;

public class GreeterTests
{
    [Fact]
    public void Greet_ABlankName_GreetsTheWorld()
    {
        Assert.Equal("Hello, world!", Greeter.Greet("  "));
    }
}
