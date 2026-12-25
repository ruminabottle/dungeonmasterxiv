namespace DungeonMasterXIV.Net;

/// <summary>Why hosting or joining a session failed, or None.</summary>
public enum SessionFailure
{
    None = 0,

    RelayUnreachable = 1,

    ConnectionLost = 2,

    SessionCodeNotActive = 3,

    PluginBehindRelay = 4,

    RelayBehindPlugin = 5,

    RegistrationNotAnswered = 6,

    RelayAddressUnreadable = 7,

    ConnectionNeverOpened = 8,

    HostKeyUnusable = 9,

    SessionKeysUnavailable = 10,

    HostDidNotTakeRequest = 11,

    SeatExpired = 12,

    HostGone = 13,

    DifferentHost = 14,
}

/// <summary>Gives the player-facing explanation for each session failure.</summary>
public static class SessionFailureMessage
{
    public static string For(SessionFailure failure) => failure switch
    {
        SessionFailure.RelayUnreachable =>
            "The relay is not responding — the connection was refused or could not be made. "
            + "Reachability is a property of the path, so this does not say which end is at "
            + "fault: a firewall that rejects the connection outright looks exactly the same. "
            + "Check your own network as well as the relay address in settings, or point the "
            + "plugin at a different relay.",
        SessionFailure.ConnectionLost =>
            "The connection to the relay dropped. The relay was reachable a moment ago, so check your "
            + "own network first.",
        SessionFailure.SessionCodeNotActive =>
            "No session is running under that code. Check the code with your DM — codes belong to a "
            + "session that is live now, so one from last week will not work until they start again.",
        SessionFailure.PluginBehindRelay =>
            "This plugin is too old for that relay. Update the plugin and try again — the relay "
            + "speaks a newer version of the session protocol than this build does.",
        SessionFailure.RelayBehindPlugin =>
            "That relay is older than this plugin and cannot speak to it. Nothing on your side is "
            + "wrong: the relay has to be updated, or you can point the plugin at a different one in "
            + "settings.",
        SessionFailure.RelayAddressUnreadable =>
            "The relay address in settings could not be read, so nothing was contacted — this says "
            + "nothing about the relay or about your own network. Check what you typed in settings: "
            + "it has to be a full address beginning with wss://, like " + RelayEndpoint.Default + ".",
        SessionFailure.ConnectionNeverOpened =>
            "The connection to the relay never finished opening — it was still being attempted when "
            + "time ran out. That can be the relay, and it can equally be something between you and "
            + "it: a firewall that silently drops a connection looks exactly like a relay that is "
            + "not there, where one that refuses fails immediately. Check your own network as well "
            + "as the relay address in settings.",
        SessionFailure.RegistrationNotAnswered =>
            "The relay accepted the connection but never confirmed the session code. The relay is "
            + "reachable, so this is not your network — try starting the session again, and if it "
            + "keeps happening the relay is not answering registrations.",
        SessionFailure.SessionKeysUnavailable =>
            "The session did not start: this build could not create the session keys it needs. "
            + "Nothing was sent and no session exists. The plugin cannot tell why they could not be "
            + "created, so this is not a setting to change here — please report it with your "
            + "platform and how you launch the game.",
        SessionFailure.HostKeyUnusable =>
            "Your DM's plugin sent an answer this plugin could not use, so you have not joined. You "
            + "may be on different versions of the plugin - check you are both up to date, then ask "
            + "again.",
        SessionFailure.HostDidNotTakeRequest =>
            "Your DM's plugin answered but did not take your request. You may be on different "
            + "versions of the plugin - check you are both up to date, then ask again.",
        SessionFailure.SeatExpired =>
            "You were away too long to rejoin automatically. Ask to join again.",
        SessionFailure.HostGone =>
            "The DM did not come back in time, so the session ended. The DM can resume the campaign, "
            + "and you can join again when they do.",
        SessionFailure.DifferentHost =>
            "A different session answered on this code, so you are not in it. Check the code with your DM, "
            + "then ask to join again.",
        _ => string.Empty,
    };
}
