using System;
using System.Security.Cryptography;

namespace DungeonMasterXIV.Net;

/// <summary>Starts and stops hosting: makes host keys, asks for the usual session code or a random one, and releases resources on start and stop.</summary>
internal sealed class HostRunner
{
    private readonly HostSession _host;
    private readonly SessionResources _resources;
    private readonly OutboundHandshake _handshake;
    private readonly Func<SessionKeyExchange> _newKeys;
    private readonly Action _synchronise;

    public HostRunner(
        HostSession host,
        SessionResources resources,
        OutboundHandshake handshake,
        Func<SessionKeyExchange> newKeys,
        Action synchronise)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(handshake);
        ArgumentNullException.ThrowIfNull(newKeys);
        ArgumentNullException.ThrowIfNull(synchronise);

        _host = host;
        _resources = resources;
        _handshake = handshake;
        _newKeys = newKeys;
        _synchronise = synchronise;
    }

    public SessionKeyExchange? Keys { get; private set; }

    public byte[]? ReclaimSecret { get; private set; }

    public void Start(SessionCode? usualCode = null)
    {
        // A session that failed was never stopped, so its members and lines are still held.
        _resources.Release();
        Keys?.Dispose();
        Keys = null;

        if (!SessionKeyPair.TryMake(_newKeys, out var hostKeys))
        {
            _host.Fail(SessionFailure.SessionKeysUnavailable);
            return;
        }

        Keys = hostKeys;
        ReclaimSecret = RandomNumberGenerator.GetBytes(32);
        _host.Start(usualCode ?? SessionCodeGenerator.Next(), isUsual: usualCode is not null);
        _handshake.ForgetHostRegistration();
        _synchronise();
    }

    public void Stop()
    {
        _host.Stop();
        if (ReclaimSecret is { } secret)
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        ReclaimSecret = null;
        Keys?.Dispose();
        Keys = null;
        _resources.Release();
        _handshake.ForgetHostRegistration();
        _synchronise();
    }
}
