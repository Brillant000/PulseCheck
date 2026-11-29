using System.Text.RegularExpressions;
using System.Linq;
using PulseCheck;
using Xunit;

namespace PulseCheck.Tests;

public class ReportFixesTests
{
    [Theory]
    [InlineData("Intel(R) Core(TM) i5-10400F CPU @ 2.90GHz", "LGA1200")]
    [InlineData("11th Gen Intel(R) Core(TM) i7-11700K @ 3.60GHz", "LGA1200")]
    [InlineData("Intel(R) Core(TM) i7-8700K CPU @ 3.70GHz", "LGA1151")]
    [InlineData("Intel(R) Core(TM) i5-7600K CPU @ 3.80GHz", "LGA1151")]
    [InlineData("13th Gen Intel(R) Core(TM) i5-13600K", "LGA1700")]
    [InlineData("Intel(R) Core(TM) Ultra 5 245K", "LGA1851")]
    [InlineData("AMD Ryzen 5 5600X 6-Core Processor", "AM4")]
    [InlineData("AMD Ryzen 7 7800X3D 8-Core Processor", "AM5")]
    public void The_socket_name_is_deduced_from_the_processor_model(string cpu, string socket)
        => Assert.Equal(socket, HardwareProbe.InferSocket(cpu));

    [Fact]
    public void An_unknown_processor_gives_no_socket_name()
        => Assert.Null(HardwareProbe.InferSocket("Some Future CPU"));

    [Theory] [InlineData("en")] [InlineData("fr")] [InlineData("es")] [InlineData("de")]
    public void The_new_storage_and_memory_texts_exist_in_every_language_with_the_same_placeholders(string code)
    {
        foreach (var k in new[] { "d.xmpbase", "a.b.storage3", "a.x.storage_move" })
        {
            Loc.Set("en"); var en = Loc.T(k);
            Loc.Set(code); var s = Loc.T(k);
            Assert.NotEqual(k, s);
            Assert.Equal(Regex.Matches(en, @"\{\d\}").Select(m => m.Value).OrderBy(v => v),
                         Regex.Matches(s, @"\{\d\}").Select(m => m.Value).OrderBy(v => v));
        }
        Loc.Set("en");
    }
}
