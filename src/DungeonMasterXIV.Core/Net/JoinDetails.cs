using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DungeonMasterXIV.Net;

/// <summary>What a joiner tells the host, and what the host tells it back, sealed under their shared key.</summary>
public sealed record JoinDetails
{
    public string? DisplayName { get; init; }

    /// <summary>The id the host gives an admitted joiner. Only an older plugin sends it to a host, as its claim.</summary>
    public string? ParticipantId { get; init; }

    public IReadOnlyList<byte[]>? Proofs { get; init; }

    public long? LastSequence { get; init; }

    public bool? Audiences { get; init; }

    public bool? Fights { get; init; }

    public bool? Npcs { get; init; }

    /// <summary>From the host on admitting a player: it answers a resume's challenge.</summary>
    public bool? ProvesResumes { get; init; }

    /// <summary>Random bytes a resuming member picks, which only a host holding the session key can send back.</summary>
    public byte[]? Challenge { get; init; }
}

/// <summary>Seals join details for one message type and opens them again, refusing anything that does not authenticate.</summary>
public static class JoinDetailsCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static SealedPayload Seal(byte[] key, JoinDetails details, SessionCode code, WireMessageType type)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(details);

        return SessionCipher.Seal(
            key,
            JsonSerializer.SerializeToUtf8Bytes(details, Options),
            WireEnvelope.AssociatedDataFor(code, type));
    }

    public static JoinDetails? TryOpen(byte[] key, WireEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(envelope);

        if (envelope.Nonce is null || envelope.Payload is null || envelope.Nonce.Length != SessionCipher.NonceSize)
        {
            return null;
        }

        try
        {
            var plaintext = SessionCipher.Open(
                key, SealedPayload.FromWire(envelope.Nonce, envelope.Payload), envelope.AssociatedData());
            return JsonSerializer.Deserialize<JoinDetails>(plaintext, Options);
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
