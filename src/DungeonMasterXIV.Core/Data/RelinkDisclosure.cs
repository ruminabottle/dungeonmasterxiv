namespace DungeonMasterXIV.Data;

/// <summary>The wording that confirms forgetting a stored participant id.</summary>
public static class RelinkDisclosure
{
    public const string BeginForgetting = "Forget this";

    public const string KeepIt = "Keep it";

    public const string ConfirmForget = "Forget it permanently";

    public static string BeforeForgetting(string sessionCode) =>
        $"Forget {sessionCode}?\n\n"
        + "This DM will no longer recognise you, under this code or any other. The next time you join "
        + "you arrive as a new player, and the DM approves you the same way they did the first time.\n\n"
        + "Any other entry here with the same participant ID is removed too. If this DM also saved you "
        + "under a different one, forget that entry as well.\n\n"
        + "Nothing is sent to the DM about this. They find out when you next join, because you "
        + "arrive as someone new.\n\n"
        + "This cannot be undone.";
}
