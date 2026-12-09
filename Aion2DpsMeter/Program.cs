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

device.Open(new DeviceConfiguration { Mode = DeviceModes.Promiscuous, ReadTimeout = 500 });
device.Filter = $"tcp port {port}";
device.StartCapture();

Console.WriteLine($"Монитор статов запущен (порт {port}). Спринти / кувыркайся / взлети! Enter — выход.\n");
Console.ReadLine();

device.StopCapture();
device.Close();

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

        if (pkt.Length >= pos + 6 && pkt[pos] == 0x00 && pkt[pos + 1] == 0x8D)
            ParseStatPacket(pkt, pos);
    }
}

void ParseStatPacket(byte[] pkt, int opPos)
{
    int p = opPos + 2;
    if (!TryReadVarInt(pkt, ref p, out uint actorId)) return;
    if (p + 2 > pkt.Length) return;
    p++; // 01
    byte count = pkt[p++];

    for (int i = 0; i < count && p + 5 <= pkt.Length; i++)
    {
        byte statId = pkt[p++];
        int val = BitConverter.ToInt32(pkt, p);
        p += 4;
        Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Actor:{actorId} | Stat#{statId:X2} = {val,10:N0}");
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