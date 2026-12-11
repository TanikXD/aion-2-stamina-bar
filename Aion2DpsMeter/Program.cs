using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using K4os.Compression.LZ4;
using PacketDotNet;
using SharpPcap;

var conn = FindAionConnection();
if (conn == null) { Console.WriteLine("Aion 2 не найден!"); return; }
var (localIp, port) = conn.Value;
using var device = FindDeviceByIp(localIp);
if (device == null) { Console.WriteLine("Адаптер не найден!"); return; }

var streamBuffer = new List<byte>();
object sync = new();
byte[]? myActorBytes = null;
uint myActorId = 0;
bool isCapturing = false;
string phase = "";

device.OnPacketArrival += (sender, e) =>
{
    var raw = e.GetPacket();
    var packet = Packet.ParsePacket(raw.LinkLayerType, raw.Data);
    var tcp = packet.Extract<TcpPacket>();
    if (tcp?.PayloadData == null || tcp.PayloadData.Length == 0 || tcp.SourcePort != port) return;
    lock (sync)
    {
        streamBuffer.AddRange(tcp.PayloadData);
        ProcessStream(streamBuffer, allowCompressed: true);
    }
};

device.Open(new DeviceConfiguration { Mode = DeviceModes.Promiscuous, ReadTimeout = 1 });
device.Filter = $"tcp port {port}";
device.StartCapture();

Console.Clear();
Console.WriteLine("=== ТОЧНЫЙ ПОИСК БОЕВОЙ СТОЙКИ (ТОЛЬКО ТВОЙ ПЕРСОНАЖ) ===");
Console.WriteLine("ШАГ 1: Переключись в игру и сделай 1 КУВЫРОК (или пробеги спринтом 1 сек), чтобы я узнал твой ActorID...");

while (myActorBytes == null)
    Thread.Sleep(100);

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine($"\n[OK!] Твой персонаж найден: ActorID={myActorId} ({BitConverter.ToString(myActorBytes).Replace("-", " ")})");
Console.ResetColor();

Console.WriteLine("\nШАГ 2: Встань смирно с УБРАННЫМ оружием и нажми Enter.");
Console.ReadLine();

isCapturing = true;
phase = "[ВХОД В БОЙ]";
Console.ForegroundColor = ConsoleColor.Yellow;
Console.WriteLine("\n>>> ДОСТАНЬ ОРУЖИЕ (или введи перса в боевую стойку, чтобы свиток потух) -> затем нажми Enter...");
Console.ResetColor();
Console.ReadLine();

phase = "[ВЫХОД ИЗ БОЯ]";
Console.ForegroundColor = ConsoleColor.Green;
Console.WriteLine("\n>>> УБЕРИ ОРУЖИЕ (подожди, пока свиток снова загорится) -> затем нажми Enter...");
Console.ResetColor();
Console.ReadLine();

device.StopCapture();
device.Close();
Console.WriteLine("\nГотово! Скинь скриншот того, что вывелось.");

void ProcessStream(List<byte> buf, bool allowCompressed)
{
    while (buf.Count > 0)
    {
        int pos = 0;
        if (!TryReadVarInt(buf, ref pos, out uint totalLen)) break;
        if (totalLen < 4 || totalLen > 65536) { buf.RemoveAt(0); continue; }
        int packetSize = pos + ((int)totalLen - 4);
        if (buf.Count < packetSize) break;

        byte[] pkt = buf.GetRange(0, packetSize).ToArray();
        buf.RemoveRange(0, packetSize);

        if (allowCompressed && pkt.Length > pos + 5 && pkt[pos] == 0xFF)
        {
            TryDecodeLz4Bundle(pkt, pos);
            continue;
        }

        if (pkt.Length < pos + 2) continue;
        byte op0 = pkt[pos], op1 = pkt[pos + 1];

        // Шаг 1: ищем твой ActorID по пакету стамины Stat#03
        if (myActorBytes == null && op0 == 0x00 && op1 == 0x8D && pkt.Length >= pos + 7)
        {
            int p = pos + 2;
            int idStart = p;
            if (TryReadVarInt(pkt, ref p, out uint id))
            {
                int idEnd = p;
                p++; // 01
                byte count = p < pkt.Length ? pkt[p++] : (byte)0;
                for (int i = 0; i < count && p + 5 <= pkt.Length; i++)
                {
                    if (pkt[p] == 0x03)
                    {
                        myActorId = id;
                        myActorBytes = pkt[idStart..idEnd];
                        break;
                    }
                    p += 5;
                }
            }
            continue;
        }

        if (!isCapturing || myActorBytes == null) continue;

        // Игнорируем пинг и обычную стамину
        if (op0 == 0x00 && (op1 == 0x36 || op1 == 0x8D)) continue;

        // Показываем ЛЮБОЙ пакет, где есть твой ActorID (кроме обычного шага 1D/1A/1B/1C 37)
        bool hasMyId = Contains(pkt, pos + 2, myActorBytes);
        if (hasMyId)
        {
            if (op1 == 0x37 && (op0 == 0x1D || op0 == 0x1A || op0 == 0x1B || op0 == 0x1C)) continue;
            Console.ForegroundColor = ConsoleColor.White;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {phase} [МОЙ ID] Op=[{op0:X2} {op1:X2}] Len={pkt.Length} | {BitConverter.ToString(pkt).Replace("-", " ")}");
            Console.ResetColor();
        }
        else
        {
            // Игнорируем чужую возню, но показываем редкие неизвестные опкоды (на всякий случай)
            if (op1 == 0x37 || op1 == 0x38 || op1 == 0x36 || op1 == 0x8D || op1 == 0x56 || op1 == 0x8A) continue;
            Console.ForegroundColor = ConsoleColor.DarkGray;
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] {phase} [РЕДКИЙ] Op=[{op0:X2} {op1:X2}] Len={pkt.Length} | {BitConverter.ToString(pkt).Replace("-", " ")}");
            Console.ResetColor();
        }
    }
}

void TryDecodeLz4Bundle(byte[] pkt, int opPos)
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

static bool Contains(byte[] haystack, int start, byte[] needle)
{
    for (int i = start; i <= haystack.Length - needle.Length; i++)
    {
        bool ok = true;
        for (int j = 0; j < needle.Length; j++)
            if (haystack[i + j] != needle[j]) { ok = false; break; }
        if (ok) return true;
    }
    return false;
}

static bool LooksLikePacketStream(ReadOnlySpan<byte> data)
{
    int idx = 0, count = 0;
    while (idx < data.Length)
    {
        int p = idx;
        if (!TryReadVarIntSpan(data, ref p, out uint totalLen)) return false;
        if (totalLen < 4 || totalLen > 65536) return false;
        int pktSize = (p - idx) + ((int)totalLen - 4);
        if (idx + pktSize > data.Length) return false;
        idx += pktSize; count++;
    }
    return count > 0 && idx == data.Length;
}

static bool TryReadVarIntSpan(ReadOnlySpan<byte> data, ref int pos, out uint value)
{
    value = 0; int shift = 0, start = pos;
    while (pos < data.Length && pos - start < 5)
    {
        byte b = data[pos++]; value |= (uint)(b & 0x7F) << shift;
        if ((b & 0x80) == 0) return true; shift += 7;
    }
    return false;
}

static bool TryReadVarInt(IReadOnlyList<byte> data, ref int pos, out uint value)
{
    value = 0; int shift = 0, start = pos;
    while (pos < data.Count && pos - start < 5)
    {
        byte b = data[pos++]; value |= (uint)(b & 0x7F) << shift;
        if ((b & 0x80) == 0) return true; shift += 7;
    }
    return false;
}

static ICaptureDevice? FindDeviceByIp(IPAddress localIp)
{
    var devices = CaptureDeviceList.Instance;
    foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        if (nic.GetIPProperties().UnicastAddresses.Any(u => u.Address.Equals(localIp)))
            return devices.FirstOrDefault(d => d.Name.Contains(nic.Id, StringComparison.OrdinalIgnoreCase));
    return null;
}

static (IPAddress LocalIp, int RemotePort)? FindAionConnection()
{
    var aionPids = Process.GetProcesses()
        .Where(p => p.ProcessName.Contains("AION", StringComparison.OrdinalIgnoreCase))
        .Select(p => (uint)p.Id).ToHashSet();
    if (aionPids.Count == 0) return null;
    int size = 0; GetExtendedTcpTable(IntPtr.Zero, ref size, true, 2, 5, 0);
    IntPtr ptr = Marshal.AllocHGlobal(size);
    try
    {
        if (GetExtendedTcpTable(ptr, ref size, true, 2, 5, 0) != 0) return null;
        int count = Marshal.ReadInt32(ptr); IntPtr rowPtr = ptr + 4; int rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();
        for (int i = 0; i < count; i++)
        {
            var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr); rowPtr += rowSize;
            if (row.dwState != 5 || !aionPids.Contains(row.dwOwningPid)) continue;
            int rPort = ((int)(row.dwRemotePort & 0xFF) << 8) | ((int)(row.dwRemotePort >> 8) & 0xFF);
            var remoteIp = new IPAddress(row.dwRemoteAddr);
            if (IPAddress.IsLoopback(remoteIp) || rPort == 443 || rPort == 80) continue;
            return (new IPAddress(row.dwLocalAddr), rPort);
        }
    }
    finally { Marshal.FreeHGlobal(ptr); }
    return null;
}

[DllImport("iphlpapi.dll", SetLastError = true)]
static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int pdwSize, bool bOrder, int ulAf, int tableClass, uint reserved);
[StructLayout(LayoutKind.Sequential)]
struct MIB_TCPROW_OWNER_PID { public uint dwState, dwLocalAddr, dwLocalPort, dwRemoteAddr, dwRemotePort, dwOwningPid; }