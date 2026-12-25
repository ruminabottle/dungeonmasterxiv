using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using DungeonMasterXIV.Encounters;
using DungeonMasterXIV.Net;

namespace DungeonMasterXIV.Windows;

/// <summary>A line with one name in it, kept apart so that only the name is cut when space is short.</summary>
internal readonly record struct NamedLine(string Before, string Name, string After)
{
    public static implicit operator NamedLine(string text) => new(text, string.Empty, string.Empty);

    public override string ToString() => Before + Name + After;
}

/// <summary>Someone admitted to the session, as the DM's fight needs to know them.</summary>
internal sealed record TablePlayer(string Seat, string Name, bool Connected, bool SupportsFights);

/// <summary>What a player has asked of the DM's fight and not yet seen happen.</summary>
internal readonly record struct AskedOfFight(FightRequestKind Kind, Guid CombatantId, Guid? TurnId);

/// <summary>The words of the Initiative tab, and which of them apply. It draws nothing.</summary>
internal static class FightText
{
    public const string NoNumber = "–";

    private const string Separator = " · ";

    /// <summary>What adding an NPC to initiative also does while there is no fight.</summary>
    public const string StartsAFight = "No fight yet, so this starts one. Players are told to roll.";

    public static string BonusRange => $"The bonus goes from -{Fight.MaxBonus} to +{Fight.MaxBonus}.";

    public static string Bonus(int bonus) => bonus.ToString("+0;-0", CultureInfo.InvariantCulture);

    /// <summary>Reads a typed bonus; an empty box is +0.</summary>
    public static bool TryReadBonus(string typed, out int bonus)
    {
        bonus = 0;
        return string.IsNullOrWhiteSpace(typed)
            || (int.TryParse(typed, NumberStyles.Integer, CultureInfo.InvariantCulture, out bonus)
                && bonus is >= -Fight.MaxBonus and <= Fight.MaxBonus);
    }

    /// <summary>The number shown in a row; someone deferring has no place, so none is shown.</summary>
    public static string Number(int? number, bool deferring) =>
        number is { } given && !deferring ? given.ToString(CultureInfo.InvariantCulture) : NoNumber;

    // The DM's screen.

    public static string DmStatus(IReadOnlyFight fight)
    {
        if (fight.Phase == FightPhase.Setup)
        {
            return "Setting up";
        }

        return Find(fight, fight.ActingId) switch
        {
            null => $"Round {fight.Round}",
            { Hidden: true } acting => $"Round {fight.Round} · acting now · {HiddenNote(fight, acting)}",
            _ => $"Round {fight.Round} · acting now",
        };
    }

    public static NamedLine DmHeadline(IReadOnlyFight fight) => fight.Phase == FightPhase.Setup
        ? WaitingFor(fight.Combatants)
        : Find(fight, fight.ActingId) is { } acting ? new NamedLine(string.Empty, acting.Name, string.Empty)
        : fight.NextId is null ? "Nobody left to act"
        : "Nobody is acting";

    public static NamedLine DmNext(IReadOnlyFight fight) =>
        Find(fight, fight.NextId) is { } next ? new NamedLine("Next: ", next.Name, string.Empty) : string.Empty;

    /// <summary>Where Back goes. Someone it brings back into the fight may return under another name, so they are not named.</summary>
    public static string BackTo(IReadOnlyFight fight) => Find(fight, fight.BackToId) is { } acting
        ? $"Back to {acting.Name}'s turn"
        : "Undo the removal and go back to that turn";

    /// <summary>Who has not rolled: the players first, then the DM's own once every player has.</summary>
    public static NamedLine WaitingFor(IReadOnlyList<Combatant> combatants)
    {
        if (combatants.Count == 0)
        {
            return "Nobody in the fight yet";
        }

        var waiting = combatants.Where(c => c.Number is null && c.OwnerSeat is not null).ToList();
        if (waiting.Count == 0)
        {
            waiting = combatants.Where(c => c.Number is null).ToList();
        }

        return waiting.Count switch
        {
            0 => "Ready to start",
            1 => new NamedLine("Waiting for ", waiting[0].Name, string.Empty),
            _ => new NamedLine("Waiting for ", waiting[0].Name, $" and {waiting.Count - 1} more"),
        };
    }

    /// <summary>Whether anyone is without a number, or any of the DM's own.</summary>
    public static bool AnyoneToRollFor(IReadOnlyFight fight, bool monstersOnly) =>
        fight.Combatants.Any(c => c.Number is null && (!monstersOnly || c.OwnerSeat is null));

    /// <summary>Whether a player's combatant is without a number.</summary>
    public static bool AnyPlayerToRollFor(IReadOnlyFight fight) =>
        fight.Combatants.Any(c => c.Number is null && c.OwnerSeat is not null);

    /// <summary>What the DM's row says after the name. A player running a monster comes last, where there is room to cut.</summary>
    public static NamedLine DmNote(IReadOnlyFight fight, Combatant combatant, IReadOnlyList<TablePlayer> table)
    {
        var owner = OwnerOf(combatant, table);
        var isMonster = combatant.CharacterOf is null;
        List<string> notes = [];

        if (combatant.Hidden)
        {
            notes.Add(HiddenNote(fight, combatant));
        }

        if (combatant.Defeated)
        {
            notes.Add("defeated");
        }

        if (combatant.Deferring)
        {
            notes.Add(fight.ComingIn.Contains(combatant.Id) ? "coming in next" : "deferring");
        }

        if (combatant.OwnerSeat is not null && owner is not { Connected: true })
        {
            notes.Add("away");
        }

        if (combatant is { OwnerSeat: null, Hidden: false } && !isMonster)
        {
            notes.Add("run by you");
        }

        if (NumberNote(fight, combatant) is { } number)
        {
            notes.Add(number);
        }

        if (owner is null || combatant.OwnerSeat == combatant.CharacterOf || owner.Name == combatant.Name)
        {
            return string.Join(Separator, notes);
        }

        notes.Add("run by ");
        return new NamedLine(string.Join(Separator, notes), owner.Name, string.Empty);
    }

    // Players go on seeing someone hidden during their turn until their view moves on.
    private static string HiddenNote(IReadOnlyFight fight, Combatant hidden) =>
        fight.Shown?.ActingId == hidden.Id ? "hidden after this turn" : "hidden";

    /// <summary>Where the number shown comes from. Someone deferring shows none.</summary>
    private static string? NumberNote(IReadOnlyFight fight, Combatant combatant) =>
        combatant.Deferring ? null
        : combatant.SetByDm ? "set by DM"
        : combatant.CharacterOf is null && fight.Phase == FightPhase.Setup ? InitiativeRoll.Expression(combatant.Bonus)
        : combatant.Number is null ? "not rolled"
        : null;

    /// <summary>The line under a row whose player cannot see the fight, or null.</summary>
    public static NamedLine? NeedsUpdating(Combatant combatant, IReadOnlyList<TablePlayer> table) =>
        OwnerOf(combatant, table) is { SupportsFights: false } owner
            ? new NamedLine(string.Empty, owner.Name, "'s plugin needs updating for initiative")
            : default(NamedLine?);

    /// <summary>Whether a combatant has someone with the same number just above it, and just below.</summary>
    public static (bool Up, bool Down) TieMoves(IReadOnlyList<Combatant> combatants, Guid id)
    {
        for (var i = 0; i < combatants.Count; i++)
        {
            if (combatants[i].Id == id)
            {
                return (IsTied(i, i - 1), IsTied(i, i + 1));
            }
        }

        return (false, false);

        bool IsTied(int one, int other) =>
            other >= 0 && other < combatants.Count
            && combatants[one] is { Number: not null, Deferring: false }
            && !combatants[other].Deferring
            && combatants[one].Number == combatants[other].Number;
    }

    /// <summary>The players at the table who can be added, by the same rule the host uses.</summary>
    public static List<TablePlayer> NotInFight(IReadOnlyFight fight, IReadOnlyList<TablePlayer> table) =>
        [.. table.Where(player => !fight.PlaysACharacter(player.Seat))];

    /// <summary>Why these monsters cannot be added, or null when they can.</summary>
    public static string? AddRefusal(string name, int count, int? bonus, int alreadyIn) =>
        string.IsNullOrWhiteSpace(name) ? "Give it a name."
        : !DisplayName.TryParse(name, out _) ? NameRefusal(name.Trim())
        : count is < 1 or > Fight.MaxPerAdd ? $"Add 1 to {Fight.MaxPerAdd} at a time."
        : bonus is null ? BonusRange
        : FullRefusal(count, alreadyIn);

    internal static string NameRefusal(string name, string? otherwise = null) =>
        DisplayName.IsReserved(name) ? "That name is kept for the DM."
        : new StringInfo(name).LengthInTextElements > DisplayName.MaxLength
            || Encoding.UTF8.GetByteCount(name) >= DisplayName.MaxUtf8Bytes
            ? $"That name is too long. Use up to {DisplayName.MaxLength} characters."
        : otherwise ?? "Names can use letters, numbers, spaces and - ' . only.";

    public static string? FullRefusal(int count, int alreadyIn)
    {
        var room = Fight.MaxCombatants - alreadyIn;
        return count <= room ? null
            : room <= 0 ? $"The fight is full. It holds {Fight.MaxCombatants}."
            : $"Only {room} more will fit. A fight holds {Fight.MaxCombatants}.";
    }

    // A player's screen. It reads only what the host sent, so it can say no more than that.

    public static string PlayerStatus(FightView view, AskedOfFight? asked)
    {
        var phase = view.Phase == FightViewPhase.Setup ? "A fight is starting" : $"Round {view.Round}";
        var doing = asked?.Kind switch
        {
            FightRequestKind.EndTurn => "Ending your turn…",
            FightRequestKind.Defer => "Deferring…",
            FightRequestKind.Roll => "Sending your roll…",
            FightRequestKind.TakeTurnNext => "Asked to go next",
            _ => null,
        };

        if (doing is not null)
        {
            return phase + Separator + doing;
        }

        return DeferringOf(view) switch
        {
            [] => phase,
            [var one] when OwnsSeveral(view) => $"{phase} · {one.Name} is deferring",
            [_] => $"{phase} · you're deferring",
            var several => $"{phase} · {several.Count} of yours are deferring",
        };
    }

    public static NamedLine PlayerHeadline(FightView view)
    {
        if (view.Phase == FightViewPhase.Setup)
        {
            return ToRoll(view) is { } roller
                ? new NamedLine("Roll initiative, ", roller.Name, string.Empty)
                : "Waiting for the DM to start";
        }

        return Find(view, view.ActingId) switch
        {
            null => "Waiting for the first turn",
            { Yours: true } yours => new NamedLine("Your turn, ", yours.Name, string.Empty),
            var other => new NamedLine(string.Empty, other.Name, " is acting"),
        };
    }

    public static NamedLine PlayerNext(FightView view) => Find(view, view.NextId) switch
    {
        null => string.Empty,
        { Yours: true } when !OwnsSeveral(view) => "You're next",
        var next => new NamedLine("Next: ", next.Name, string.Empty),
    };

    public static string PlayerNote(FightViewRow row)
    {
        List<string> notes = [];
        if (row.Yours)
        {
            notes.Add("you");
        }

        if (row.Defeated)
        {
            notes.Add("defeated");
        }

        if (row.Deferring)
        {
            notes.Add("deferring");
        }
        else if (row.SetByDm)
        {
            notes.Add("set by DM");
        }
        else if (row.Number is null)
        {
            notes.Add("not rolled");
        }

        return string.Join(Separator, notes);
    }

    /// <summary>The first of this player's combatants still to roll, or null.</summary>
    public static FightViewRow? ToRoll(FightView view) =>
        view.Rows.FirstOrDefault(row => row is { Yours: true, Number: null, Defeated: false });

    /// <summary>Those of this player's combatants who are deferring.</summary>
    public static List<FightViewRow> DeferringOf(FightView view) =>
        [.. view.Rows.Where(row => row is { Yours: true, Deferring: true, Defeated: false })];

    /// <summary>Those of them with a reason to ask: one who is shown as next already has their turn coming.</summary>
    public static List<FightViewRow> CanComeIn(FightView view) =>
        [.. DeferringOf(view).Where(row => row.Id != view.NextId)];

    public static bool OwnsSeveral(FightView view) => view.Rows.Count(row => row.Yours) > 1;

    /// <summary>Whether a request may still be on its way, as far as this player can see.</summary>
    public static bool IsPending(AskedOfFight asked, FightView view) =>
        Find(view, asked.CombatantId) is { } row && asked.Kind switch
        {
            FightRequestKind.Roll => row.Number is null,
            FightRequestKind.TakeTurnNext => row.Deferring && view.TurnId == asked.TurnId,
            _ => view.TurnId == asked.TurnId,
        };

    public static Combatant? Find(IReadOnlyFight fight, Guid? id) =>
        id is null ? null : fight.Combatants.FirstOrDefault(combatant => combatant.Id == id);

    public static FightViewRow? Find(FightView view, Guid? id) =>
        id is null ? null : view.Rows.FirstOrDefault(row => row.Id == id);

    private static TablePlayer? OwnerOf(Combatant combatant, IReadOnlyList<TablePlayer> table) =>
        combatant.OwnerSeat is { } seat ? table.FirstOrDefault(player => player.Seat == seat) : null;
}
