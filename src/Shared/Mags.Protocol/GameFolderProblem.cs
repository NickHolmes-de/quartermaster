using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mags.Protocol;

/// <summary>
/// Why a game's folder set as the override is not used, or one picked was not kept (docs/game.md "The Folder and the
/// Channel"): a fixed set the window puts into words, so that no path crosses the pipe back in a reason.
/// </summary>
[JsonConverter(typeof(GameFolderProblemConverter))]
public enum GameFolderProblem
{
    /// <summary>
    /// Not on a drive of this PC that Windows reports as fixed or removable, as given or through a link (GAME-21): a
    /// network drive, a UNC or device path, or a relative one.
    /// </summary>
    NotOnThisPc,

    /// <summary>No channel's folder: neither the channel's folder, its <c>Bin64</c> folder, nor the executable in it.</summary>
    NoChannelFolder,
}

/// <summary>Writes a <see cref="GameFolderProblem"/> as its camelCase name, and reads no number.</summary>
internal sealed class GameFolderProblemConverter() : JsonStringEnumConverter<GameFolderProblem>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
