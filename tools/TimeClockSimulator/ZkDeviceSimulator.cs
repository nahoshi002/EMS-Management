using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Ems.Tools.TimeClockSimulator;

/// <summary>Một lượt chấm công trên máy giả lập: mã người (PIN), giờ đồng hồ máy, trạng thái, kiểu xác thực.</summary>
public sealed record SimulatedPunch(string Pin, DateTime LocalTime, byte Status = 0, byte Punch = 1);

/// <summary>
/// Máy chấm công ZKTeco GIẢ LẬP (giao thức TCP, cổng mặc định 4370) để thử chức năng "kết nối máy qua IP" khi chưa có máy thật (chốt 2026-11-23:
/// triển khai thực tế làm sau). Hỗ trợ: kết nối (có/không mật khẩu Comm Key), đọc tùy chọn (~SerialNumber, ~DeviceName, ~Platform), phiên bản, giờ máy,
/// số người/lượt, đọc người dùng và nhật ký chấm công qua bộ đệm (PREPARE_BUFFER/READ_BUFFER) theo bản ghi 40 byte (máy đời mới) hoặc 8 byte (đời cũ).
/// </summary>
public sealed class ZkDeviceSimulator : IAsyncDisposable
{
    private const ushort CmdConnect = 1000, CmdExit = 1001, CmdAuth = 1102, CmdAckOk = 2000, CmdAckError = 2001, CmdAckUnauth = 2005,
        CmdOptionsRrq = 11, CmdGetFreeSizes = 50, CmdGetTime = 201, CmdGetVersion = 1100, CmdPrepareData = 1500, CmdData = 1501, CmdFreeData = 1502,
        CmdPrepareBuffer = 1503, CmdReadBuffer = 1504, CmdAttLogRrq = 13, CmdUserTempRrq = 9;

    private static readonly byte[] Magic = [0x50, 0x50, 0x82, 0x7D];
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly object _gate = new();
    private readonly List<SimulatedPunch> _punches = [];

    public ZkDeviceSimulator(string serialNumber = "SIM0001", int? commKey = null, int port = 0, bool legacyRecords = false, IPAddress? bind = null)
    {
        SerialNumber = serialNumber;
        CommKey = commKey;
        LegacyRecords = legacyRecords;
        _listener = new TcpListener(bind ?? IPAddress.Loopback, port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _loop = Task.Run(AcceptLoopAsync);
    }

    public string SerialNumber { get; }

    public int? CommKey { get; }

    /// <summary>true = bản ghi 8 byte (chỉ số thứ tự người dùng) như máy đời cũ; false = 40 byte có mã người.</summary>
    public bool LegacyRecords { get; }

    public int Port { get; }

    public string DeviceName { get; set; } = "MB360 (giả lập)";

    public DateTime DeviceTime { get; set; } = DateTime.Now;

    /// <summary>Số lần có phiên kết nối (để kiểm tra phía EMS có đóng phiên).</summary>
    public int Sessions { get; private set; }

    public void Add(params SimulatedPunch[] punches)
    {
        lock (_gate) _punches.AddRange(punches);
    }

    private List<SimulatedPunch> Snapshot()
    {
        lock (_gate) return [.. _punches];
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_stop.Token);
            }
            catch
            {
                return;
            }
            Sessions++;
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using var _ = client;
        var stream = client.GetStream();
        ushort session = (ushort)Random.Shared.Next(1, 0xFFFE);
        var authed = CommKey is null;
        byte[]? buffer = null;
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var top = new byte[8];
                await stream.ReadExactlyAsync(top, _stop.Token);
                var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(top.AsSpan(4));
                var body = new byte[length];
                await stream.ReadExactlyAsync(body, _stop.Token);
                var command = BinaryPrimitives.ReadUInt16LittleEndian(body);
                var reply = BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(6));
                var data = body.AsSpan(8).ToArray();
                async Task Send(ushort cmd, byte[] payload) => await stream.WriteAsync(Packet(cmd, session, reply, payload), _stop.Token);

                if (command == CmdConnect)
                {
                    await Send(authed ? CmdAckOk : CmdAckUnauth, []);
                    continue;
                }
                if (command == CmdAuth)
                {
                    authed = CommKey is not null && data.AsSpan().SequenceEqual(MakeCommKey(CommKey.Value, session));
                    await Send(authed ? CmdAckOk : CmdAckUnauth, []);
                    continue;
                }
                if (!authed)
                {
                    await Send(CmdAckUnauth, []);
                    continue;
                }
                switch (command)
                {
                    case CmdExit:
                        await Send(CmdAckOk, []);
                        return;
                    case CmdOptionsRrq:
                    {
                        var key = Encoding.ASCII.GetString(data).TrimEnd('\0');
                        var value = key switch
                        {
                            "~SerialNumber" => SerialNumber,
                            "~DeviceName" => DeviceName,
                            "~Platform" => "ZMM220_TFT",
                            _ => null,
                        };
                        await Send(value is null ? CmdAckError : CmdAckOk, value is null ? [] : Encoding.UTF8.GetBytes($"{key}={value}\0"));
                        break;
                    }
                    case CmdGetVersion:
                        await Send(CmdAckOk, Encoding.ASCII.GetBytes("Ver 6.60 Sim\0"));
                        break;
                    case CmdGetTime:
                    {
                        var t = new byte[4];
                        BinaryPrimitives.WriteUInt32LittleEndian(t, EncodeTime(DeviceTime));
                        await Send(CmdAckOk, t);
                        break;
                    }
                    case CmdGetFreeSizes:
                    {
                        var sizes = new byte[92];
                        BinaryPrimitives.WriteInt32LittleEndian(sizes.AsSpan(16), Users().Count);
                        BinaryPrimitives.WriteInt32LittleEndian(sizes.AsSpan(32), Snapshot().Count);
                        await Send(CmdAckOk, sizes);
                        break;
                    }
                    case CmdPrepareBuffer:
                    {
                        var what = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(1));
                        buffer = what == CmdAttLogRrq ? AttendanceBuffer() : what == CmdUserTempRrq ? UserBuffer() : null;
                        if (buffer is null)
                        {
                            await Send(CmdAckError, []);
                            break;
                        }
                        var ok = new byte[9];
                        BinaryPrimitives.WriteUInt32LittleEndian(ok.AsSpan(1), (uint)buffer.Length);
                        await Send(CmdAckOk, ok);
                        break;
                    }
                    case CmdReadBuffer:
                    {
                        var start = BinaryPrimitives.ReadInt32LittleEndian(data);
                        var size = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4));
                        var chunk = buffer!.AsSpan(start, size).ToArray();
                        var prepare = new byte[8];
                        BinaryPrimitives.WriteUInt32LittleEndian(prepare, (uint)chunk.Length);
                        await Send(CmdPrepareData, prepare);
                        // Máy thật chia dữ liệu thành nhiều gói CMD_DATA rồi gửi CMD_ACK_OK.
                        for (var offset = 0; offset < chunk.Length; offset += 1024)
                            await Send(CmdData, chunk.AsSpan(offset, Math.Min(1024, chunk.Length - offset)).ToArray());
                        await Send(CmdAckOk, []);
                        break;
                    }
                    case CmdFreeData:
                        buffer = null;
                        await Send(CmdAckOk, []);
                        break;
                    default:
                        await Send(CmdAckError, []);
                        break;
                }
            }
        }
        catch
        {
            // EMS đóng kết nối hoặc dừng giả lập.
        }
    }

    private List<string> Users() => Snapshot().Select(p => p.Pin).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();

    private byte[] AttendanceBuffer()
    {
        var punches = Snapshot();
        var users = Users();
        var size = LegacyRecords ? 8 : 40;
        var buffer = new byte[4 + punches.Count * size];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(punches.Count * size));
        for (var i = 0; i < punches.Count; i++)
        {
            var r = buffer.AsSpan(4 + i * size, size);
            var p = punches[i];
            var uid = (ushort)(users.IndexOf(p.Pin) + 1);
            if (LegacyRecords)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(r, uid);
                r[2] = p.Status;
                BinaryPrimitives.WriteUInt32LittleEndian(r[3..], EncodeTime(p.LocalTime));
                r[7] = p.Punch;
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(r, uid);
                Encoding.ASCII.GetBytes(p.Pin).CopyTo(r.Slice(2, 24));
                r[26] = p.Status;
                BinaryPrimitives.WriteUInt32LittleEndian(r[27..], EncodeTime(p.LocalTime));
                r[31] = p.Punch;
            }
        }
        return buffer;
    }

    private byte[] UserBuffer()
    {
        var users = Users();
        var buffer = new byte[4 + users.Count * 72];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, (uint)(users.Count * 72));
        for (var i = 0; i < users.Count; i++)
        {
            var u = buffer.AsSpan(4 + i * 72, 72);
            BinaryPrimitives.WriteUInt16LittleEndian(u, (ushort)(i + 1));
            Encoding.ASCII.GetBytes($"User {users[i]}").CopyTo(u.Slice(11, 24));
            Encoding.ASCII.GetBytes(users[i]).CopyTo(u.Slice(48, 24));
        }
        return buffer;
    }

    private static byte[] Packet(ushort command, ushort session, ushort reply, byte[] data)
    {
        var body = new byte[8 + data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(body, command);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(4), session);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(6), reply);
        data.CopyTo(body, 8);
        long sum = 0;
        for (var i = 0; i + 1 < body.Length; i += 2)
        {
            sum += body[i] | (body[i + 1] << 8);
            if (sum > ushort.MaxValue) sum -= ushort.MaxValue;
        }
        if (body.Length % 2 == 1) sum += body[^1];
        while (sum > ushort.MaxValue) sum -= ushort.MaxValue;
        sum = ~sum;
        while (sum < 0) sum += ushort.MaxValue;
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), (ushort)sum);
        var packet = new byte[8 + body.Length];
        Magic.CopyTo(packet, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), (uint)body.Length);
        body.CopyTo(packet, 8);
        return packet;
    }

    private static byte[] MakeCommKey(int key, ushort session, byte ticks = 50)
    {
        uint k = 0;
        for (var i = 0; i < 32; i++) k = (key & (1 << i)) != 0 ? (k << 1) | 1 : k << 1;
        k = unchecked(k + session);
        var b = BitConverter.GetBytes(k);
        if (!BitConverter.IsLittleEndian) Array.Reverse(b);
        b[0] ^= (byte)'Z';
        b[1] ^= (byte)'K';
        b[2] ^= (byte)'S';
        b[3] ^= (byte)'O';
        return [(byte)(b[2] ^ ticks), (byte)(b[3] ^ ticks), ticks, (byte)(b[1] ^ ticks)];
    }

    private static uint EncodeTime(DateTime d) =>
        (uint)(((d.Year % 100) * 12 * 31 + (d.Month - 1) * 31 + d.Day - 1) * (24 * 60 * 60) + (d.Hour * 60 + d.Minute) * 60 + d.Second);

    private bool _disposed;

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return; // tắt máy giả lập giữa chừng rồi "await using" giải phóng lần nữa
        _disposed = true;
        _stop.Cancel();
        _listener.Stop();
        try
        {
            await _loop;
        }
        catch
        {
            // đang dừng
        }
        _stop.Dispose();
    }
}
