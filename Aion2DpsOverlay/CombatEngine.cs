using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using K4os.Compression.LZ4;
using PacketDotNet;
using SharpPcap;

namespace Aion2DpsOverlay;

public class CombatEngine : IDisposable
{
    private readonly AppSettings _settings;
    private readonly Dictionary<uint, string> _skillNames = new();
    private readonly Dictionary<uint, ActorStats> _combatStats = new();
    private readonly Dictionary<uint, string> _actorNames = new();
    private readonly List<byte> _streamBuffer = new();
    private readonly object _sync = new();

    private ICaptureDevice? _device;
    private int _activePort;
    private DateTime? _fightStart;
    private DateTime _lastHitTime = DateTime.MinValue;
    private CancellationTokenSource? _cts;

    private volatile bool _isDpsRunning;
    private volatile bool _isGameRunning;

    private uint _myActorId;
    private int _staminaCurrent = 141_200;
    private int _staminaMax = 141_200;
    private bool _hasStaminaData;
    private bool _staminaWasRising;
    private DateTime _lastStaminaTime = DateTime.MinValue;
    private DateTime _lastCalibratedAt = DateTime.MinValue;
    private DateTime _lastDodgeSignalAt = DateTime.MinValue;
    private double _regenRatePerSec = 25_000;
    private int _dodgeCandidate;
    private int _dodgeCandidateCount;

    public string StatusKey { get; private set; } = "Searching";
    public bool IsDpsRunning => _isDpsRunning;
    public bool IsGameProcessRunning => _isGameRunning;
    public bool IsInCombat => (DateTime.Now - _lastHitTime).TotalSeconds < 8.0;

    public CombatEngine(AppSettings settings)
    {
        _settings = settings;
        LoadOrCreateSkillsJson();
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        Task.Run(() => MonitorLoop(_cts.Token));
    }

    public void StartDps() => _isDpsRunning = true;
    public void StopDps() => _isDpsRunning = false;

    public void ResetCombat()
    {
        lock (_sync)
        {
            _combatStats.Clear();
            _fightStart = null;
            _lastHitTime = DateTime.MinValue;
        }
    }

    public StaminaSnapshot GetStamina()
    {
        lock (_sync)
        {
            var now = DateTime.Now;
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

            bool inCombat = IsInCombat;
            int cost = Math.Max(1000, inCombat ? _settings.DodgeCostCombat : _settings.DodgeCostPeace);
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

            return new StaminaSnapshot(
                pct, _staminaCurrent, _staminaMax, _hasStaminaData, isCalibrated,
                dodgesLeft, maxDodges, nextProgress, secToNext, _staminaWasRising, inCombat, cost);
        }
    }

    public CombatSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            double sec = _fightStart.HasValue
                ? Math.Max(1.0, (_lastHitTime - _fightStart.Value).TotalSeconds)
                : 0.0;

            var list = _combatStats.Values
                .Where(a => a.TotalDamage > 0)
                .OrderByDescending(a => a.TotalDamage)
                .Take(10)
                .Select(a =>
                {
                    string name = _actorNames.TryGetValue(a.Id, out var n) ? n : $"Actor#{a.Id}";
                    var skills = a.Skills
                        .OrderByDescending(kv => kv.Value)
                        .Take(8)
                        .Select(kv => new SkillData(
                            _skillNames.TryGetValue(kv.Key, out var sn) ? sn : $"Skill#{kv.Key}",
                            kv.Value,
                            a.TotalDamage > 0 ? kv.Value * 100.0 / a.TotalDamage : 0))
                        .ToList();

                    return new ActorData(a.Id, name, a.TotalDamage, sec > 0 ? a.TotalDamage / sec : 0, a.TotalHeal, a.Hits, skills);
                })
                .ToList();

            return new CombatSnapshot(Loc.T(_settings.Language, StatusKey), sec, _isDpsRunning, list);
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

                if (!aionExists && _device != null)
                {
                    StopCapture();
                    StatusKey = "Searching";
                }

                if (_device == null && aionExists)
                {
                    var conn = FindAionConnection();
                    if (conn != null)
                    {
                        var (localIp, remotePort) = conn.Value;
                        var dev = FindDeviceByIp(localIp);
                        if (dev != null)
                        {
                            StartCapture(dev, remotePort);
                            StatusKey = "Online";
                        }
                        else
                        {
                            StatusKey = "NoAdapter";
                        }
                    }
                    else
                    {
                        StatusKey = "Entering";
                    }
                }
            }
            catch
            {
                StatusKey = "NetError";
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

            if (pkt.Length >= pos + 4 && pkt[pos] == 0x04 && pkt[pos + 1] == 0x38)
                ProcessCombatPacket(pkt, pos);
            else if (pkt.Length >= pos + 4 && pkt[pos] == 0x04 && pkt[pos + 1] == 0x8D)
                ParseActorNamePacket(pkt, pos);
            else if (pkt.Length >= pos + 6 && pkt[pos] == 0x00 && pkt[pos + 1] == 0x8D)
                ParseStatPacket(pkt, pos);
            else if (pkt.Length >= pos + 4 && pkt[pos] == 0x03 && pkt[pos + 1] == 0x8D)
                ParseDodgeSignalPacket(pkt, pos);
        }
    }

    private void ParseDodgeSignalPacket(byte[] pkt, int opPos)
    {
        int p = opPos + 2;
        if (!TryReadVarInt(pkt, ref p, out uint actorId)) return;
        if (_myActorId == 0 || actorId == _myActorId)
            _lastDodgeSignalAt = DateTime.Now;
    }

    private void ParseStatPacket(byte[] pkt, int opPos)
    {
        int p = opPos + 2;
        if (!TryReadVarInt(pkt, ref p, out uint actorId)) return;
        if (p + 2 > pkt.Length) return;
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

                    if (_hasStaminaData && _settings.AutoDetectDodgeCost && signalMatched && drop >= 5_000 && drop <= 35_000)
                    {
                        int rounded = (int)(Math.Round(drop / 500.0) * 500);
                        if (Math.Abs(rounded - _dodgeCandidate) <= 500)
                        {
                            _dodgeCandidateCount++;
                            if (_dodgeCandidateCount >= 2)
                            {
                                if (IsInCombat && _settings.DodgeCostCombat != rounded)
                                {
                                    _settings.DodgeCostCombat = rounded;
                                    _settings.Save();
                                }
                                else if (!IsInCombat && _settings.DodgeCostPeace != rounded)
                                {
                                    _settings.DodgeCostPeace = rounded;
                                    _settings.Save();
                                }
                            }
                        }
                        else
                        {
                            _dodgeCandidate = rounded;
                            _dodgeCandidateCount = 1;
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

    private void ParseActorNamePacket(byte[] pkt, int opPos)
    {
        int p = opPos + 2;
        if (!TryReadVarInt(pkt, ref p, out _)) return;
        p += 4;
        if (p >= pkt.Length) return;
        if (!TryReadVarInt(pkt, ref p, out uint actorId)) return;
        p += 2;
        if (p >= pkt.Length) return;

        byte nameLen = pkt[p++];
        if (nameLen >= 2 && nameLen <= 32 && p + nameLen <= pkt.Length)
            _actorNames[actorId] = Encoding.UTF8.GetString(pkt, p, nameLen);
    }

    private void ProcessCombatPacket(byte[] pkt, int opPos)
    {
        int p = opPos + 2;
        if (!TryReadVarInt(pkt, ref p, out uint targetId)) return;
        if (p + 2 > pkt.Length) return;
        byte flags0 = pkt[p++];
        byte flags1 = pkt[p++];

        if (!TryReadVarInt(pkt, ref p, out uint casterId)) return;
        if (p + 3 > pkt.Length) return;
        uint skillId = (uint)(pkt[p] | (pkt[p + 1] << 8) | (pkt[p + 2] << 16));
        p += 3;

        if (skillId == 212788) return;
        if ((flags0 & 0x04) == 0) return;

        int anchor = FindZeroTriple(pkt, p + 3);
        if (anchor < 0) return;

        p = anchor + 3;
        if (!TryReadVarInt(pkt, ref p, out _)) return;
        if (pkt.Length - p <= 2) return;
        if (!TryReadVarInt(pkt, ref p, out uint mainAmount)) return;
        if (mainAmount == 0 || mainAmount > 10_000_000) return;

        bool isHeal = (targetId == casterId);
        var now = DateTime.Now;

        // Фиксируем боевое состояние для доджей даже если подсчет DPS на паузе
        if (!isHeal) _lastHitTime = now;

        if (!_isDpsRunning) return;

        if (!isHeal && (_fightStart == null || (now - _lastHitTime).TotalSeconds > 10))
        {
            _combatStats.Clear();
            _fightStart = now;
        }

        if (!_combatStats.TryGetValue(casterId, out var stats))
            _combatStats[casterId] = stats = new ActorStats(casterId);

        if (isHeal) stats.TotalHeal += mainAmount;
        else
        {
            stats.TotalDamage += mainAmount;
            stats.Hits++;
            stats.Skills[skillId] = stats.Skills.GetValueOrDefault(skillId) + mainAmount;
        }
    }

    private void LoadOrCreateSkillsJson()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "skills.json");
        var defaults = new Dictionary<uint, string>
        {
            [233024]  = "Возмездие земли",
            [243024]  = "Громовой удар",
            [253024]  = "Электрический разряд",
            [263034]  = "Карающая молния",
            [303024]  = "Клеймо бессилия",
            [622824]  = "Возмездие природы",
            [952785]  = "Благосклонность Владык",
            [952786]  = "Благосклонность Владык",
            [1022017] = "Сияющее покровительство",
            [1022785] = "Сияющее покровительство+"
        };

        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<Dictionary<uint, string>>(File.ReadAllText(path));
                if (loaded != null)
                {
                    foreach (var kv in loaded) _skillNames[kv.Key] = kv.Value;
                    return;
                }
            }
            foreach (var kv in defaults) _skillNames[kv.Key] = kv.Value;
            File.WriteAllText(path, JsonSerializer.Serialize(defaults, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            foreach (var kv in defaults) _skillNames[kv.Key] = kv.Value;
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
            .Select(p => (uint)p.Id)
            .ToHashSet();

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

    private static int FindZeroTriple(byte[] data, int startIndex)
    {
        for (int i = Math.Max(0, startIndex); i <= data.Length - 5; i++)
            if (data[i] == 0x00 && data[i + 1] == 0x00 && data[i + 2] == 0x00) return i;
        return -1;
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

    private class ActorStats(uint id)
    {
        public uint Id { get; } = id;
        public ulong TotalDamage { get; set; }
        public ulong TotalHeal { get; set; }
        public int Hits { get; set; }
        public Dictionary<uint, ulong> Skills { get; } = new();
    }
}

public record SkillData(string Name, ulong Damage, double Percent);
public record ActorData(uint Id, string Name, ulong TotalDamage, double Dps, ulong TotalHeal, int Hits, List<SkillData> Skills);
public record CombatSnapshot(string Status, double DurationSec, bool IsDpsRunning, List<ActorData> Actors);
public record StaminaSnapshot(
    double Percent, int Current, int Max, bool HasData, bool IsCalibrated,
    int DodgesLeft, int MaxDodges, double NextDodgeProgress, double SecToNextDodge, bool IsRegenerating,
    bool IsInCombat, int ActiveDodgeCost);