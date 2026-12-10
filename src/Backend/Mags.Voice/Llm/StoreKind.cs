namespace Mags.Voice.Llm;

/// <summary>What a table's column holds, which decides how a value of it is cleaned or rounded in a query's result (docs/crew-member-query.md "The Views").</summary>
public enum StoreKind
{
    /// <summary>A name from the game, cleaned and cut as a <see cref="GameName"/> is.</summary>
    Name,

    /// <summary>
    /// A place's description from the game: cleaned as a name is, but cut at <see cref="Text.GameText.LongestDescription"/>
    /// characters, since a name's 64 would cut a sentence. The number check reads it as a name, so that no figure in it is
    /// allowed.
    /// </summary>
    Description,

    /// <summary>A whole number the store numbers its rows by.</summary>
    Key,

    /// <summary>A fixed word of the app's: an activity, a kind, a grade.</summary>
    Word,

    /// <summary>A local date, <c>YYYY-MM-DD</c>, or a month, <c>YYYY-MM</c>.</summary>
    Date,

    /// <summary>A figure, rounded by its <see cref="StoreUnit"/>.</summary>
    Figure,
}
