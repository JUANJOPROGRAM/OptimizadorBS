using System.Text;
using OptimizadorBS.Core;

namespace OptimizadorBS.Tests;

public class ConfTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Replace_changes_only_requested_values(string newLine)
    {
        using var world = new World();
        var original = World.Conf(newLine);
        File.WriteAllBytes(Path.Combine(world.Root, "c"), Encoding.UTF8.GetBytes(original));
        var path = Path.Combine(world.Root, "c");

        BluestacksConf.WriteAtomic(path, BluestacksConf.Replace(BluestacksConf.Read(path), new Dictionary<string, string>
        {
            ["bst.instance.Pie64.cpus"] = "6",
            ["bst.instance.Pie64.does_not_exist"] = "1",
        }));

        var expected = original.Replace("Pie64.cpus=\"4\"", "Pie64.cpus=\"6\"");
        Assert.Equal(Encoding.UTF8.GetBytes(expected), File.ReadAllBytes(path));
        Assert.Single(Directory.GetFiles(world.Root, "c*"));
    }

    [Fact]
    public void Parse_and_replace_keep_bom_and_odd_values()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("a.b=\"x=\"y\" ñ\"\r\nsin valor\r\n")).ToArray();
        var text = Encoding.Latin1.GetString(bytes);
        Assert.Equal("x=\"y\" ñ", BluestacksConf.Utf8(BluestacksConf.Parse(text)["a.b"]));
        Assert.Equal(text, BluestacksConf.Replace(text, new Dictionary<string, string>()));
        var changed = BluestacksConf.Replace(text, new Dictionary<string, string> { ["a.b"] = "1" });
        Assert.StartsWith("\u00EF\u00BB\u00BFa.b=\"1\"\r\n", changed);
    }
}
