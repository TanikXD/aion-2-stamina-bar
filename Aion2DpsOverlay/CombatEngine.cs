using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using K4os.Compression.LZ4;
using PacketDotNet;
using SharpPcap;

namespace Aion2DpsOverlay;

public record StaminaSnapshot(
    double Percent, int Current, int Max, bool HasData, bool IsCalibrated,
    int DodgesLeft, int MaxDodges, double NextDodgeProgress, double SecToNextDodge, bool IsRegenerating,
    bool IsInCombat, int ActiveDodgeCost, DateTime CombatEnteredAt, DateTime CombatExitedAt,
    bool IsSprinting, bool JustDodged);

public class CombatEngine : IDisposable
{
    private readonly AppSettings _settings;
    private readonly List<byte> _streamBuffer = new();
    private readonly object _sync = new();

    private ICaptureDevice? _device;
    private int _activePort;
    private CancellationTokenSource? _cts;

    private volatile bool _isGameRunning;
    private uint _myActorId;
    private bool _isInCombat;

    private int _staminaCurrent = 141_200;
    private int _staminaMax = 141_200;
    private bool _hasStaminaData;
    private bool _staminaWasRising;
    private DateTime _lastStaminaTime = DateTime.MinValue;
    private DateTime _lastCalibratedAt = DateTime.MinValue;
    private DateTime _lastDodgeSignalAt = DateTime.MinValue;
    private DateTime _lastSprintAt = DateTime.MinValue;
    private DateTime _lastDodgeAt = DateTime.MinValue;
    private double _regenRatePerSec = 25_000;
    private int _dodgeCandidate;
    private int _dodgeCandidateCount;

    private bool _wasInCombat;
    private DateTime _combatEnteredAt = DateTime.MinValue;
    private DateTime _combatExitedAt = DateTime.MinValue;

    public bool IsGameProcessRunning => _isGameRunning;
    public bool IsInCombat => _isInCombat;

    public CombatEngine(AppSettings settings)
    {
        _settings = settings;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        Task.Run(() => MonitorLoop(_cts.Token));
    }

    public StaminaSnapshot GetStamina()
    {
        lock (_sync)
        {
            var now = DateTime.Now;
            bool inCombat = _isInCombat;

            if (inCombat && !_wasInCombat)
            {
                _combatEnteredAt = now;
                _wasInCombat = true;
            }
            else if (!inCombat && _wasInCombat)
            {
                _combatExitedAt = now;
                _wasInCombat = false;
            }

            double silenceSec = _lastStaminaTime == DateTime.MinValue ? 0.0 : (now - _lastStaminaTime).TotalSeconds;

            if (_hasStaminaData && _staminaWasRising && _staminaCurrent > 5_000 && silenceSec >= 2.0)
            {
                if (Math.Abs(_staminaMax - _staminaCurrent) > 100)
                {
                    _staminaMax = _staminaCurrent;
                    _lastCalibratedAt = now;
                }
                _staminaWasRising = false;
            }

            double pct = _staminaMax > 0
                ? Math.Clamp(_staminaCurrent * 100.0 / _staminaMax, 0.0, 100.0)
                : 100.0;
            bool isCalibrated = (now - _lastCalibratedAt).TotalSeconds < 2.5;

            int cost = inCombat
                ? (int)(Math.Max(1000, _settings.DodgeCostPeace) * 2.5)
                : Math.Max(1000, _settings.DodgeCostPeace);

            int minThreshold = (int)Math.Round(_staminaMax * (_settings.DodgeMinReservePercent / 100.0));
            int reserve = Math.Max(cost, minThreshold);
            int baseFloor = reserve - cost;

            double extraRegen = 0.0;
            if (_hasStaminaData && _staminaWasRising && silenceSec > 0 && silenceSec < 1.5)
                extraRegen = _regenRatePerSec * silenceSec;

            int dodgesLeft = _staminaCurrent >= reserve ? (_staminaCurrent - baseFloor) / cost : 0;
            int maxDodges = _staminaMax >= reserve ? (_staminaMax - baseFloor) / cost : 0;

            double nextProgress;
            double secToNext = 0.0;

            if (dodgesLeft >= maxDodges)
            {
                nextProgress = 1.0;
            }
            else if (_staminaCurrent < reserve)
            {
                nextProgress = Math.Min(0.95, (_staminaCurrent + extraRegen) / reserve);
                if (_staminaWasRising && _regenRatePerSec > 500)
                {
                    double needed = Math.Max(0.0, reserve - (_staminaCurrent + extraRegen));
                    secToNext = Math.Clamp(needed / _regenRatePerSec, 0.0, 30.0);
                }
            }
            else
            {
                int mod = (_staminaCurrent - baseFloor) % cost;
                nextProgress = Math.Min(0.95, (mod + extraRegen) / cost);
                if (_staminaWasRising && _regenRatePerSec > 500)
                {
                    double needed = Math.Max(0.0, cost - (mod + extraRegen));
                    secToNext = Math.Clamp(needed / _regenRatePerSec, 0.0, 30.0);
                }
            }

            bool isSprinting = (now - _lastSprintAt).TotalSeconds < 0.75;
            bool justDodged = (now - _lastDodgeAt).TotalSeconds < 0.85;

            return new StaminaSnapshot(
                pct, _staminaCurrent, _staminaMax, _hasStaminaData, isCalibrated,
                dodgesLeft, maxDodges, nextProgress, secToNext, _staminaWasRising,
                inCombat, cost, _combatEnteredAt, _combatExitedAt, isSprinting, justDodged);
        }
    }

    private async Task MonitorLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                bool aionExists = Process.GetProcesses()
                    .Any(p => p.ProcessName.Contains("AION", StringComparison.OrdinalIgnoreCase));
                _isGameRunning = aionExists;

                if (!aionExists && _device != null) StopCapture();

                if (_device == null && aionExists)
                {
                    var conn = FindAionConnection();
                    if (conn != null)
                    {
                        var (localIp, remotePort) = conn.Value;
                        var dev = FindDeviceByIp(localIp);
                        if (dev != null) StartCapture(dev, remotePort);
                    }
                }
            }
            catch
            {
                StopCapture();
            }

            await Task.Delay(1500, ct);
        }
    }

    private void StartCapture(ICaptureDevice dev, int port)
    {
        _activePort = port;
        _device = dev;
        _device.OnPacketArrival += OnPacketArrival;
        _device.Open(new DeviceConfiguration { Mode = DeviceModes.Promiscuous, ReadTimeout = 1 });
        _device.Filter = $"tcp port {port}";
        _device.StartCapture();
    }

    private void StopCapture()
    {
        if (_device != null)
        {
            try { _device.StopCapture(); } catch { }
            try { _device.Close(); } catch { }
            _device.Dispose();
            _device = null;
        }
        _isInCombat = false;
    }

    private void OnPacketArrival(object sender, PacketCapture e)
    {
        var raw = e.GetPacket();
        var packet = Packet.ParsePacket(raw.LinkLayerType, raw.Data);
        var tcp = packet.Extract<TcpPacket>();
        if (tcp?.PayloadData == null || tcp.PayloadData.Length == 0 || tcp.SourcePort != _activePort)
            return;

        lock (_sync)
        {
            _streamBuffer.AddRange(tcp.PayloadData);
            ProcessStream(_streamBuffer, allowCompressed: true);
        }
    }

    private void ProcessStream(List<byte> buf, bool allowCompressed)
    {
        while (buf.Count > 0)
        {
            int pos = 0;
            if (!TryReadVarInt(buf, ref pos, out uint totalLen))
                break;

            if (totalLen < 4 || totalLen > 65536)
            {
                buf.RemoveAt(0);
                continue;
            }

            int packetSize = pos + ((int)totalLen - 4);
            if (buf.Count < packetSize)
                break;

            byte[] pkt = buf.GetRange(0, packetSize).ToArray();
            buf.RemoveRange(0, packetSize);

            if (allowCompressed && pkt.Length > pos + 5 && pkt[pos] == 0xFF)
            {
                TryDecodeLz4Bundle(pkt, pos);
                continue;
            }

            if (pkt.Length >= pos + 6 && pkt[pos] == 0x21 && pkt[pos + 1] == 0x8D)
            {
                ParseCombatStatePacket(pkt, pos);
            }
            else if (pkt.Length >= pos + 6 && pkt[pos] == 0x00 && pkt[pos + 1] == 0x8D)
            {
                ParseStatPacket(pkt, pos);
            }
            else if (pkt.Length >= pos + 4 && pkt[pos] == 0x03 && pkt[pos + 1] == 0x8D)
            {
                int p = pos + 2;
                if (TryReadVarInt(pkt, ref p, out uint actorId) && (_myActorId == 0 || actorId == _myActorId))
                {
                    _lastDodgeSignalAt = DateTime.Now;
                    _lastDodgeAt = DateTime.Now;
                }
            }
        }
    }

    private void ParseCombatStatePacket(byte[] pkt, int opPos)
    {
        int p = opPos + 2;
        if (!TryReadVarInt(pkt, ref p, out uint actorId)) return;
        if (_myActorId == 0 || actorId != _myActorId) return;
        if (p + 2 > pkt.Length) return;

        p++; // 00
        byte state = pkt[p];
        _isInCombat = state != 0;
    }

    private void ParseStatPacket(byte[] pkt, int opPos)
    {
        int p = opPos + 2;
        if (!TryReadVarInt(pkt, ref p, out uint actorId)) return;
        if (p + 2 > pkt.Length) return;

        if (_myActorId != 0 && actorId != _myActorId) return;

        p++;
        byte count = pkt[p++];

        for (int i = 0; i < count && p + 5 <= pkt.Length; i++)
        {
            byte statId = pkt[p++];
            int val = BitConverter.ToInt32(pkt, p);
            p += 4;

            if (statId == 0x03 && val >= 0 && val <= 5_000_000)
            {
                _myActorId = actorId;
                var now = DateTime.Now;

                if (val > _staminaCurrent)
                {
                    _staminaWasRising = true;
                    if (_lastStaminaTime != DateTime.MinValue)
                    {
                        double dt = (now - _lastStaminaTime).TotalSeconds;
                        if (dt > 0.1 && dt < 2.0)
                        {
                            double rate = (val - _staminaCurrent) / dt;
                            if (rate > 1_000 && rate < 150_000)
                                _regenRatePerSec = _regenRatePerSec * 0.6 + rate * 0.4;
                        }
                    }
                }
                else if (val < _staminaCurrent)
                {
                    _staminaWasRising = false;
                    int preDodge = _staminaCurrent;
                    int drop = preDodge - val;

                    bool signalMatched = (now - _lastDodgeSignalAt).TotalMilliseconds < 600;
                    if (signalMatched || drop >= 4500)
                        _lastDodgeAt = now;
                    else if (drop > 0)
                        _lastSprintAt = now;

                    if (_hasStaminaData && _settings.AutoDetectDodgeCost && signalMatched)
                    {
                        if (!_isInCombat && drop >= 5_000 && drop <= 16_000)
                        {
                            int rounded = (int)(Math.Round(drop / 500.0) * 500);
                            if (Math.Abs(rounded - _dodgeCandidate) <= 500)
                            {
                                _dodgeCandidateCount++;
                                if (_dodgeCandidateCount >= 2 && _settings.DodgeCostPeace != rounded)
                                {
                                    _settings.DodgeCostPeace = rounded;
                                    _settings.Save();
                                }
                            }
                            else
                            {
                                _dodgeCandidate = rounded;
                                _dodgeCandidateCount = 1;
                            }
                        }

                        if (_staminaMax > 0)
                        {
                            double prePct = Math.Floor(preDodge * 100.0 / _staminaMax);
                            if (prePct < _settings.DodgeMinReservePercent && prePct >= 1.0)
                            {
                                _settings.DodgeMinReservePercent = prePct;
                                _settings.Save();
                                _lastCalibratedAt = now;
                            }
                        }
                    }
                }

                _lastStaminaTime = now;
                _hasStaminaData = true;
                _staminaCurrent = val;
                if (val > _staminaMax)
                {
                    _staminaMax = val;
                    _lastCalibratedAt = now;
                }
            }
        }
    }

    private void TryDecodeLz4Bundle(byte[] pkt, int opPos)
    {
        byte[] outBuf = new byte[65536];
        for (int offset = opPos + 2; offset <= Math.Min(opPos + 10, pkt.Length - 2); offset++)
        {
            try
            {
                int decoded = LZ4Codec.Decode(pkt, offset, pkt.Length - offset, outBuf, 0, outBuf.Length);
                if (decoded > 6 && LooksLikePacketStream(outBuf.AsSpan(0, decoded)))
                {
                    var innerBuf = new List<byte>(outBuf.AsSpan(0, decoded).ToArray());
                    ProcessStream(innerBuf, allowCompressed: false);
                    return;
                }
            }
            catch { }
        }
    }

    private static ICaptureDevice? FindDeviceByIp(IPAddress localIp)
    {
        var devices = CaptureDeviceList.Instance;
        if (IPAddress.IsLoopback(localIp))
            return devices.FirstOrDefault(d => d.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase));

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(localIp)))
            {
                var match = devices.FirstOrDefault(d => d.Name.Contains(nic.Id, StringComparison.OrdinalIgnoreCase));
                if (match != null) return match;
            }
        }
        return devices.FirstOrDefault(d => !d.Description.Contains("WAN Miniport", StringComparison.OrdinalIgnoreCase) && !d.Description.Contains("Loopback", StringComparison.OrdinalIgnoreCase));
    }

    private static (IPAddress LocalIp, int RemotePort)? FindAionConnection()
    {
        var aionPids = Process.GetProcesses()
            .Where(p => p.ProcessName.Contains("AION", StringComparison.OrdinalIgnoreCase))
            .Select(p => (uint)p.Id).ToHashSet();
        if (aionPids.Count == 0) return null;

        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, true, 2, 5, 0);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            if (GetExtendedTcpTable(ptr, ref size, true, 2, 5, 0) != 0) return null;
            int count = Marshal.ReadInt32(ptr);
            IntPtr rowPtr = ptr + 4;
            int rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();

            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr);
                rowPtr += rowSize;

                if (row.dwState != 5 || !aionPids.Contains(row.dwOwningPid)) continue;

                int rPort = ((int)(row.dwRemotePort & 0xFF) << 8) | ((int)(row.dwRemotePort >> 8) & 0xFF);
                var remoteIp = new IPAddress(row.dwRemoteAddr);
                if (IPAddress.IsLoopback(remoteIp) || rPort == 443 || rPort == 80) continue;

                return (new IPAddress(row.dwLocalAddr), rPort);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        return null;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved);

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint dwState, dwLocalAddr, dwLocalPort, dwRemoteAddr, dwRemotePort, dwOwningPid;
    }

    private static bool LooksLikePacketStream(ReadOnlySpan<byte> data)
    {
        int idx = 0, count = 0;
        while (idx < data.Length)
        {
            int p = idx;
            if (!TryReadVarIntSpan(data, ref p, out uint totalLen)) return false;
            if (totalLen < 4 || totalLen > 65536) return false;
            int pktSize = (p - idx) + ((int)totalLen - 4);
            if (idx + pktSize > data.Length) return false;
            idx += pktSize;
            count++;
        }
        return count > 0 && idx == data.Length;
    }

    private static bool TryReadVarIntSpan(ReadOnlySpan<byte> data, ref int pos, out uint value)
    {
        value = 0;
        int shift = 0, start = pos;
        while (pos < data.Length && pos - start < 5)
        {
            byte b = data[pos++];
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return true;
            shift += 7;
        }
        return false;
    }

    private static bool TryReadVarInt(IReadOnlyList<byte> data, ref int pos, out uint value)
    {
        value = 0;
        int shift = 0, start = pos;
        while (pos < data.Count && pos - start < 5)
        {
            byte b = data[pos++];
            value |= (uint)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return true;
            shift += 7;
        }
        return false;
    }

    public void Dispose()
    {
        _cts?.Cancel();
        StopCapture();
    }
}