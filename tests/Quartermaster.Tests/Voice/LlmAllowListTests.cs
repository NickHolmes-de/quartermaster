using System.Text.Json;
using Quartermaster.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

public sealed class LlmAllowListTests
{
    [Fact]
    public void GameName_IsMadeOnlyThroughTheCleaning_AndIsCleanedAndCut()
    {
        Assert.Empty(typeof(GameName).GetConstructors());
        var name = GameName.Of("‮Marker\u001B" + new string('x', 100));

        Assert.Equal("Marker" + new string('x', GameText.LongestName - "Marker".Length), name.Text);
        Assert.Equal("Cutlass Black", GameName.OfShip("DRAK_Cutlass_Black").Text);
        Assert.Null(GameName.Of(null));
    }

    [Fact]
    public void GameName_ReadBackFromJson_IsCleanedAndCutAgain()
    {
        var json = "{\"activity\":\"mining\",\"ship\":\"\\u202Ex" + new string('y', 100) + "\",\"date\":\"2026-11-28\",\"profit\":\"41,000\",\"hours\":\"2.5\",\"running_costs\":\"0\"}";

        var read = JsonSerializer.Deserialize(json, LlmJson.Default.RunResult)!;

        Assert.Equal(GameName.Of("x" + new string('y', 100)), read.Ship);
        Assert.Equal(GameText.LongestName, read.Ship!.Text.Length);
    }

    [Fact]
    public void TheJsonContext_WritesNoToolResultButTheDebriefsARefusalAndAFixedNote()
    {
        Assert.Equal(
            [typeof(RunDebriefFigures), typeof(SessionDebriefFigures), typeof(ToolError), typeof(ToolNote)],
            JsonContextTypes().OrderBy(t => t.Name, StringComparer.Ordinal));
    }

    /// <summary>
    /// The text fields of the allow-list's records that hold no name from the game: each is a figure, a date, a key from
    /// the code's enums, a note from a fixed set, or a run's place among the last ten as an ordinal (<c>3rd</c>). A
    /// string field added under any other name fails <see cref="EveryNameField_IsAGameName_AndEveryOtherTextFieldIsKnown"/>
    /// until it is a <see cref="GameName"/> or is added here.
    /// </summary>
    private static readonly string[] TextNotNames =
    [
        "activity", "date", "error", "hours", "legs", "median_rate", "more_runs", "note", "of", "open_runs", "place", "profit",
        "rate", "running_costs", "runs_closed", "waiting_for_label",
    ];

    [Fact]
    public void EveryNameField_IsAGameName_AndEveryOtherTextFieldIsKnown()
    {
        var fields = AllowListRecords()
            .SelectMany(type => type.GetProperties().Select(p => (Record: type.Name, Field: JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name), p.PropertyType)))
            .ToList();
        Assert.True(fields.Count > 20, $"{fields.Count} fields");

        foreach (var (record, field, type) in fields)
        {
            if (type == typeof(GameName))
            {
                Assert.True(NumberCheck.NameFields.Contains(field), $"{record}.{field} is a name the number check doesn't take out");
            }
            else if (type == typeof(string) || type == typeof(IReadOnlyList<string>))
            {
                Assert.False(NumberCheck.NameFields.Contains(field), $"{record}.{field} is a name field typed as text");
                Assert.True(TextNotNames.Contains(field), $"{record}.{field} is text that is neither a GameName nor known to hold no name");
            }
        }
    }

    /// <summary>The records the allow-list's JSON context names.</summary>
    private static IEnumerable<Type> JsonContextTypes() =>
        typeof(LlmJson).GetCustomAttributesData()
            .Where(a => a.AttributeType == typeof(System.Text.Json.Serialization.JsonSerializableAttribute))
            .Select(a => (Type)a.ConstructorArguments[0].Value!);

    /// <summary>Every record the allow-list's JSON context writes, and every record they hold, at any depth.</summary>
    private static HashSet<Type> AllowListRecords()
    {
        var found = new HashSet<Type>();
        var waiting = new Queue<Type>(JsonContextTypes());
        while (waiting.TryDequeue(out var type))
        {
            if (type.Namespace != typeof(LlmJson).Namespace || type == typeof(GameName) || !found.Add(type))
            {
                continue;
            }

            foreach (var property in type.GetProperties())
            {
                var held = property.PropertyType.IsGenericType ? property.PropertyType.GetGenericArguments()[0] : property.PropertyType;
                waiting.Enqueue(held);
            }
        }

        return found;
    }
}
