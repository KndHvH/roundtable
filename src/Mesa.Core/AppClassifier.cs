namespace Mesa.Core;

public enum ChannelId { Game, Chat, Media }

/// <summary>First guess for a program's channel. The user's own choice always wins over it.</summary>
public static class AppClassifier
{
    static readonly HashSet<string> Chat = new(StringComparer.OrdinalIgnoreCase)
        { "Discord", "DiscordPTB", "DiscordCanary", "ms-teams", "Teams", "Zoom", "Slack", "Skype", "WhatsApp", "Telegram", "TeamSpeak3", "ts3client_win64", "mumble" };
    static readonly HashSet<string> Media = new(StringComparer.OrdinalIgnoreCase)
        { "firefox", "chrome", "msedge", "brave", "opera", "vivaldi", "Spotify", "vlc", "mpv", "mpc-hc64", "foobar2000", "Microsoft.Media.Player" };
    static readonly string[] GameFolders = [@"\steamapps\common\", @"\Epic Games\", @"\GOG Galaxy\Games\", @"\Riot Games\", @"\XboxGames\", @"\Ubisoft Game Launcher\games\", @"\EA Games\"];

    public static ChannelId? Suggest(string process, string? path) =>
        Chat.Contains(process) ? ChannelId.Chat
        : Media.Contains(process) ? ChannelId.Media
        : path is not null && GameFolders.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase)) ? ChannelId.Game
        : null;
}
