using System.Text;
using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

/// <summary>A tool's result as text, for a test to look into; the app carries it as UTF-8 and never decodes it.</summary>
internal static class ToolResultText
{
    public static string Text(this ToolResultBlock result) => Encoding.UTF8.GetString(result.Content.Span);
}
