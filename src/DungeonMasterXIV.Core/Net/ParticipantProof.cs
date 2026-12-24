using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DungeonMasterXIV.Net;

/// <summary>Proves to one host, for one join, that a joiner holds a participant id, without telling that host the id.</summary>
public static class ParticipantProof
{
    /// <summary>How many values every join request carries, so their number does not say how many ids are stored.</summary>
    public const int ListLength = 8;

    private const string Label = "DungeonMasterXIV/participant-proof/v1";

    public static byte[] For(Guid participantId, SessionCode code, byte[] joinerPublicKey, byte[] hostPublicKey)
    {
        ArgumentNullException.ThrowIfNull(joinerPublicKey);
        ArgumentNullException.ThrowIfNull(hostPublicKey);

        using var mac = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, participantId.ToByteArray(bigEndian: true));
        foreach (var field in new[] { Encoding.UTF8.GetBytes(Label), Encoding.UTF8.GetBytes(code.Value), joinerPublicKey, hostPublicKey })
        {
            // Each length goes first, so bytes cannot move from one field to the next.
            var length = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32BigEndian(length, field.Length);
            mac.AppendData(length);
            mac.AppendData(field);
        }

        return mac.GetHashAndReset();
    }

    /// <summary>One proof per stored id, in the given order, filled up to the full length with random values.</summary>
    public static IReadOnlyList<byte[]> ListFor(
        IReadOnlyList<Guid> participantIds, SessionCode code, byte[] joinerPublicKey, byte[] hostPublicKey)
    {
        ArgumentNullException.ThrowIfNull(participantIds);

        return Enumerable.Range(0, ListLength)
            .Select(place => place < participantIds.Count
                ? For(participantIds[place], code, joinerPublicKey, hostPublicKey)
                : RandomNumberGenerator.GetBytes(HMACSHA256.HashSizeInBytes))
            .ToArray();
    }
}
