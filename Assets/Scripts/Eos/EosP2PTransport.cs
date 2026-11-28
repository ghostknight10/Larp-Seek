using System;
using System.Collections.Generic;
using Epic.OnlineServices;
using Epic.OnlineServices.P2P;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Netcode for GameObjects transport over Epic Online Services P2P.
///  - channel 0: reliable ordered; payloads bigger than one EOS packet (1170 B) are split/rejoined
///  - channel 1: unreliable (movement / voice)
///  - channel 2: transport ping/pong (RTT for the ping display + "connection unstable" detection)
/// EOS keeps a connection alive through short network drops (ConnectionInterrupted -> Reconnection);
/// those are reported via <see cref="IsInterrupted"/> instead of disconnecting everybody.
/// </summary>
public class EosP2PTransport : NetworkTransport
{
    const byte ChReliable = 0, ChUnreliable = 1, ChControl = 2;
    const byte FragWhole = 0, FragMore = 1, FragLast = 2;
    const byte CtlPing = 1, CtlPong = 2, CtlHello = 3;
    const int MaxPacket = P2PInterface.MAX_PACKET_SIZE;   // 1170
    const int MaxFragmentBody = MaxPacket - 1;

    /// <summary>Host to connect to (set before StartClient).</summary>
    public ProductUserId ServerUserId;

    /// <summary>True while EOS reports the link to the host (client) / any client (host) as interrupted.</summary>
    public static bool IsInterrupted { get; private set; }
    /// <summary>Seconds since we last heard from the host (client side), for the "reconnecting" warning.</summary>
    public float SecondsSinceServerHeard => _isServer ? 0f : Time.realtimeSinceStartup - _lastServerRecv;

    public override ulong ServerClientId => 0;

    P2PInterface _p2p;
    ProductUserId _local;
    SocketId _socket;
    bool _isServer, _running;
    ulong _nextClientId = 1;
    float _lastServerRecv, _clientStartTime;
    bool _clientConnected;

    readonly Dictionary<string, ulong> _idByUser = new();
    readonly Dictionary<ulong, ProductUserId> _userById = new();
    readonly Dictionary<ulong, List<byte>> _reassembly = new();
    readonly Dictionary<ulong, float> _rttMs = new();
    readonly HashSet<ulong> _interrupted = new();
    readonly Queue<(NetworkEvent ev, ulong id)> _events = new();
    readonly byte[] _recvBuf = new byte[MaxPacket];
    readonly byte[] _sendBuf = new byte[MaxPacket];
    float _nextPing;

    ulong _nRequest, _nEstablished, _nClosed, _nInterrupted;

    // ------------------------------------------------------------------ NetworkTransport

    public override void Initialize(NetworkManager networkManager = null)
    {
        var eos = EosService.Instance;
        _p2p = eos != null && eos.IsReady ? eos.Platform.GetP2PInterface() : null;
        _local = eos != null ? eos.LocalUserId : null;
        _socket = new SocketId { SocketName = EosConfig.SocketName };
        _idByUser.Clear(); _userById.Clear(); _reassembly.Clear(); _rttMs.Clear(); _interrupted.Clear(); _events.Clear();
        _nextClientId = 1;
        IsInterrupted = false;

        if (_p2p != null)
        {
            var relay = new SetRelayControlOptions { RelayControl = RelayControl.AllowRelays };
            _p2p.SetRelayControl(ref relay);
        }
    }

    public override bool StartServer()
    {
        if (!Subscribe()) return false;
        _isServer = true;
        _running = true;
        return true;
    }

    public override bool StartClient()
    {
        if (ServerUserId == null || !ServerUserId.IsValid()) { Debug.LogWarning("[EOS P2P] No host to connect to."); return false; }
        if (!Subscribe()) return false;
        _isServer = false;
        _running = true;
        _clientConnected = false;
        _clientStartTime = _lastServerRecv = Time.realtimeSinceStartup;
        Map(ServerUserId, ServerClientId);

        // Accepting our side + a first packet makes EOS negotiate the connection with the host.
        var accept = new AcceptConnectionOptions { LocalUserId = _local, RemoteUserId = ServerUserId, SocketId = _socket };
        _p2p.AcceptConnection(ref accept);
        SendControl(ServerUserId, CtlHello, 0);
        return true;
    }

    public override void Send(ulong clientId, ArraySegment<byte> payload, NetworkDelivery delivery)
    {
        if (!_running || !_userById.TryGetValue(clientId, out var user)) return;
        bool unreliable = delivery == NetworkDelivery.Unreliable || delivery == NetworkDelivery.UnreliableSequenced;

        if (unreliable && payload.Count <= MaxPacket)
        {
            SendRaw(user, ChUnreliable, payload, PacketReliability.UnreliableUnordered);
            return;
        }

        // Reliable (or an oversized unreliable batch): ordered + fragmented.
        int offset = 0;
        if (payload.Count <= MaxFragmentBody)
        {
            _sendBuf[0] = FragWhole;
            Buffer.BlockCopy(payload.Array, payload.Offset, _sendBuf, 1, payload.Count);
            SendRaw(user, ChReliable, new ArraySegment<byte>(_sendBuf, 0, payload.Count + 1), PacketReliability.ReliableOrdered);
            return;
        }
        while (offset < payload.Count)
        {
            int n = Math.Min(MaxFragmentBody, payload.Count - offset);
            _sendBuf[0] = offset + n >= payload.Count ? FragLast : FragMore;
            Buffer.BlockCopy(payload.Array, payload.Offset + offset, _sendBuf, 1, n);
            SendRaw(user, ChReliable, new ArraySegment<byte>(_sendBuf, 0, n + 1), PacketReliability.ReliableOrdered);
            offset += n;
        }
    }

    public override NetworkEvent PollEvent(out ulong clientId, out ArraySegment<byte> payload, out float receiveTime)
    {
        receiveTime = Time.realtimeSinceStartup;
        payload = default;
        clientId = 0;

        if (_running) TickPings();

        if (_events.Count > 0)
        {
            var e = _events.Dequeue();
            clientId = e.id;
            return e.ev;
        }
        if (!_running || _p2p == null) return NetworkEvent.Nothing;

        // Client: give up if the host never answers.
        if (!_isServer && !_clientConnected && Time.realtimeSinceStartup - _clientStartTime > 25f)
        {
            _running = false;
            clientId = ServerClientId;
            return NetworkEvent.Disconnect;
        }

        for (int guard = 0; guard < 256; guard++)
        {
            var opts = new ReceivePacketOptions { LocalUserId = _local, MaxDataSizeBytes = MaxPacket };
            ProductUserId peer = null;
            SocketId sock = default;
            Result r = _p2p.ReceivePacket(ref opts, ref peer, ref sock, out byte channel, new ArraySegment<byte>(_recvBuf), out uint len);
            if (r != Result.Success) return NetworkEvent.Nothing;
            if (peer == null) continue;
            if (!_idByUser.TryGetValue(peer.ToString(), out ulong id))
            {
                if (!_isServer || channel != ChControl) continue;
                // Data raced ahead of the "established" notification: register the client now.
                id = _nextClientId++;
                Map(peer, id);
                clientId = id;
                return NetworkEvent.Connect;
            }
            if (!_isServer && id == ServerClientId) _lastServerRecv = Time.realtimeSinceStartup;

            if (channel == ChControl) { HandleControl(peer, id, (int)len); continue; }

            if (channel == ChUnreliable)
            {
                var copy = new byte[len];
                Buffer.BlockCopy(_recvBuf, 0, copy, 0, (int)len);
                clientId = id;
                payload = new ArraySegment<byte>(copy);
                return NetworkEvent.Data;
            }

            if (len < 1) continue;
            byte flag = _recvBuf[0];
            if (flag == FragWhole)
            {
                var copy = new byte[len - 1];
                Buffer.BlockCopy(_recvBuf, 1, copy, 0, (int)len - 1);
                clientId = id;
                payload = new ArraySegment<byte>(copy);
                return NetworkEvent.Data;
            }
            if (!_reassembly.TryGetValue(id, out var buf)) _reassembly[id] = buf = new List<byte>(4096);
            for (int i = 1; i < len; i++) buf.Add(_recvBuf[i]);
            if (flag == FragLast)
            {
                var whole = buf.ToArray();
                buf.Clear();
                clientId = id;
                payload = new ArraySegment<byte>(whole);
                return NetworkEvent.Data;
            }
        }
        return NetworkEvent.Nothing;
    }

    public override ulong GetCurrentRtt(ulong clientId) =>
        _rttMs.TryGetValue(clientId, out float ms) ? (ulong)Mathf.Max(0f, ms) : 0UL;

    public override void DisconnectRemoteClient(ulong clientId)
    {
        if (_userById.TryGetValue(clientId, out var user)) Close(user);
        Unmap(clientId);
    }

    public override void DisconnectLocalClient()
    {
        if (ServerUserId != null) Close(ServerUserId);
        _running = false;
    }

    public override void Shutdown()
    {
        if (_p2p != null && _local != null)
        {
            foreach (var u in _userById.Values) Close(u);
            Unsubscribe();
        }
        _running = false;
        _idByUser.Clear(); _userById.Clear(); _reassembly.Clear(); _rttMs.Clear(); _interrupted.Clear(); _events.Clear();
        IsInterrupted = false;
        ServerUserId = null;
    }

    // ------------------------------------------------------------------ EOS notifications

    bool Subscribe()
    {
        if (_p2p == null || _local == null || !_local.IsValid())
        {
            Debug.LogWarning("[EOS P2P] Not signed in to EOS.");
            return false;
        }
        Unsubscribe();
        var o1 = new AddNotifyPeerConnectionRequestOptions { LocalUserId = _local, SocketId = _socket };
        _nRequest = _p2p.AddNotifyPeerConnectionRequest(ref o1, null, OnRequest);
        var o2 = new AddNotifyPeerConnectionEstablishedOptions { LocalUserId = _local, SocketId = _socket };
        _nEstablished = _p2p.AddNotifyPeerConnectionEstablished(ref o2, null, OnEstablished);
        var o3 = new AddNotifyPeerConnectionClosedOptions { LocalUserId = _local, SocketId = _socket };
        _nClosed = _p2p.AddNotifyPeerConnectionClosed(ref o3, null, OnClosed);
        var o4 = new AddNotifyPeerConnectionInterruptedOptions { LocalUserId = _local, SocketId = _socket };
        _nInterrupted = _p2p.AddNotifyPeerConnectionInterrupted(ref o4, null, OnInterrupted);
        return true;
    }

    void Unsubscribe()
    {
        if (_p2p == null) return;
        if (_nRequest != 0) _p2p.RemoveNotifyPeerConnectionRequest(_nRequest);
        if (_nEstablished != 0) _p2p.RemoveNotifyPeerConnectionEstablished(_nEstablished);
        if (_nClosed != 0) _p2p.RemoveNotifyPeerConnectionClosed(_nClosed);
        if (_nInterrupted != 0) _p2p.RemoveNotifyPeerConnectionInterrupted(_nInterrupted);
        _nRequest = _nEstablished = _nClosed = _nInterrupted = 0;
    }

    void OnRequest(ref OnIncomingConnectionRequestInfo info)
    {
        if (!_running) return;
        // Host accepts anyone (the lobby code is the gate); a client only talks to its host.
        if (!_isServer && (ServerUserId == null || info.RemoteUserId?.ToString() != ServerUserId.ToString())) return;
        var accept = new AcceptConnectionOptions { LocalUserId = _local, RemoteUserId = info.RemoteUserId, SocketId = _socket };
        _p2p.AcceptConnection(ref accept);
    }

    void OnEstablished(ref OnPeerConnectionEstablishedInfo info)
    {
        if (!_running || info.RemoteUserId == null) return;
        string key = info.RemoteUserId.ToString();

        if (_isServer)
        {
            if (_idByUser.TryGetValue(key, out ulong existing))
            {
                _interrupted.Remove(existing);   // came back after a network hiccup - same client
            }
            else
            {
                ulong id = _nextClientId++;
                Map(info.RemoteUserId, id);
                _events.Enqueue((NetworkEvent.Connect, id));
            }
        }
        else if (ServerUserId != null && key == ServerUserId.ToString())
        {
            _interrupted.Remove(ServerClientId);
            _lastServerRecv = Time.realtimeSinceStartup;
            if (!_clientConnected)
            {
                _clientConnected = true;
                _events.Enqueue((NetworkEvent.Connect, ServerClientId));
            }
        }
        IsInterrupted = _interrupted.Count > 0;
    }

    void OnInterrupted(ref OnPeerConnectionInterruptedInfo info)
    {
        if (!_running || info.RemoteUserId == null) return;
        if (_idByUser.TryGetValue(info.RemoteUserId.ToString(), out ulong id))
        {
            _interrupted.Add(id);
            IsInterrupted = true;
            Debug.LogWarning($"[EOS P2P] Connection to client {id} interrupted - waiting for it to come back.");
        }
    }

    void OnClosed(ref OnRemoteConnectionClosedInfo info)
    {
        if (!_running || info.RemoteUserId == null) return;
        if (!_idByUser.TryGetValue(info.RemoteUserId.ToString(), out ulong id)) return;
        Debug.LogWarning($"[EOS P2P] Connection to client {id} closed ({info.Reason}).");

        if (!_isServer && !_clientConnected && info.Reason != ConnectionClosedReason.ClosedByPeer)
            return; // still negotiating - keep trying until the connect timeout

        Unmap(id);
        _events.Enqueue((NetworkEvent.Disconnect, id));
        if (!_isServer) _running = false;
        IsInterrupted = _interrupted.Count > 0;
    }

    // ------------------------------------------------------------------ Ping / control

    void TickPings()
    {
        float now = Time.realtimeSinceStartup;
        if (now < _nextPing) return;
        _nextPing = now + 1f;
        uint stamp = (uint)(now * 1000f);
        foreach (var kv in _userById)
            SendControl(kv.Value, CtlPing, stamp);
    }

    void HandleControl(ProductUserId peer, ulong id, int len)
    {
        if (len < 5) return;
        byte type = _recvBuf[0];
        uint stamp = BitConverter.ToUInt32(_recvBuf, 1);
        if (type == CtlPing) SendControl(peer, CtlPong, stamp);
        else if (type == CtlPong)
        {
            float rtt = Mathf.Max(0f, Time.realtimeSinceStartup * 1000f - stamp);
            _rttMs[id] = _rttMs.TryGetValue(id, out float prev) ? Mathf.Lerp(prev, rtt, 0.3f) : rtt;
        }
    }

    readonly byte[] _ctlBuf = new byte[5];

    void SendControl(ProductUserId user, byte type, uint stamp)
    {
        _ctlBuf[0] = type;
        BitConverter.GetBytes(stamp).CopyTo(_ctlBuf, 1);
        SendRaw(user, ChControl, new ArraySegment<byte>(_ctlBuf), type == CtlHello ? PacketReliability.ReliableOrdered : PacketReliability.UnreliableUnordered);
    }

    void SendRaw(ProductUserId user, byte channel, ArraySegment<byte> data, PacketReliability reliability)
    {
        var opts = new SendPacketOptions
        {
            LocalUserId = _local,
            RemoteUserId = user,
            SocketId = _socket,
            Channel = channel,
            Data = data,
            AllowDelayedDelivery = true,   // queue while the connection is (re)negotiating
            Reliability = reliability,
            DisableAutoAcceptConnection = false
        };
        _p2p.SendPacket(ref opts);
    }

    void Close(ProductUserId user)
    {
        if (_p2p == null || user == null) return;
        var c = new CloseConnectionOptions { LocalUserId = _local, RemoteUserId = user, SocketId = _socket };
        _p2p.CloseConnection(ref c);
    }

    void Map(ProductUserId user, ulong id)
    {
        _idByUser[user.ToString()] = id;
        _userById[id] = user;
    }

    void Unmap(ulong id)
    {
        if (_userById.TryGetValue(id, out var u)) _idByUser.Remove(u.ToString());
        _userById.Remove(id);
        _reassembly.Remove(id);
        _rttMs.Remove(id);
        _interrupted.Remove(id);
    }
}
