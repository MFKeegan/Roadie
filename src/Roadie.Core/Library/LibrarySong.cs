using Roadie.Songs;

namespace Roadie.Library;

/// <summary>A custom song as the game knows it.</summary>
/// <param name="GameId">The song's id in the game's song list.</param>
public sealed record LibrarySong(string GameId, Song Song, SongDetails Details)
{
    /// <summary>Starts the id of every custom song, and of none of the game's own.</summary>
    public const string IdPrefix = "roadie-";

    public static bool IsCustom(string? gameId) => gameId?.StartsWith(IdPrefix, StringComparison.Ordinal) == true;
}
