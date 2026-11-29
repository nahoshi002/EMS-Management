using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Ems.Modules.TimeAttendance.Application;
using Ems.Modules.TimeAttendance.Application.TimeClocks;
using Microsoft.Extensions.Options;

namespace Ems.Modules.TimeAttendance.Infrastructure.TimeClocks;

/// <summary>
/// Kết nối máy chấm công ZKTeco qua giao thức TCP (cổng 4370) – chốt 2026-11-23: EMS tìm/kết nối máy qua IP tĩnh cài trên máy và tải lượt chấm.
/// Chỉ ĐỌC: không xóa nhật ký, không đổi giờ hay người dùng trên máy. Máy chỉ hỗ trợ UDP (đời cũ) chưa được hỗ trợ.
/// </summary>
internal sealed class ZkTcpConnector(IOptions<TimeOptions> options) : ITimeClockConnector
{
    public async Task<TimeClockProbe> ProbeAsync(string address, int port, int? commKey, CancellationToken cancellationToken)
    {
        await using var session = await ZkSession.OpenAsync(address, port, commKey, options.Value.TimeClock, cancellationToken);
        return await session.ProbeAsync(cancellationToken);
    }

    public async Task<(TimeClockProbe Probe, IReadOnlyList<TimeClockLog> Logs)> ReadAttendanceAsync(string address, int port, int? commKey,
        CancellationToken cancellationToken)
    {
        await using var session = await ZkSession.OpenAsync(address, port, commKey, options.Value.TimeClock, cancellationToken);
        var probe = await session.ProbeAsync(cancellationToken);
        var logs = probe.Records == 0 ? [] : await session.ReadAttendanceAsync(probe.Users, probe.Records, cancellationToken);
        return (probe, logs);
    }
}

/// <summary>Một phiên TCP với máy ZKTeco (định dạng gói như thư viện pyzk/zkemkeeper).</summary>
internal sealed class ZkSession : IAsyncDisposable
{
    internal const ushort CmdConnect = 1000, CmdExit = 1001, CmdAuth = 1102, CmdAckOk = 2000, CmdAckError = 2001, CmdAckUnauth = 2005,
        CmdOptionsRrq = 11, CmdGetFreeSizes = 50, CmdGetTime = 201, CmdGetVersion = 1100, CmdPrepareData = 1500, CmdData = 1501, CmdFreeData = 1502,
        CmdPrepareBuffer = 1503, CmdReadBuffer = 1504, CmdAttLogRrq = 13, CmdUserTempRrq = 9;

    internal const byte FctUser = 5;
    internal static readonly byte[] TcpMagic = [0x50, 0x50, 0x82, 0x7D];
    private const int MaxChunk = 0xFFC0;
    private const int MaxPacket = 4 * 1024 * 1024;

    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly TimeSpan _readTimeout;
    private ushort _session;
    private ushort _reply = ushort.MaxValue - 1;
    private bool _connected;

    private ZkSession(TcpClient tcp, TimeSpan readTimeout)
    {
        _tcp = tcp;
        _stream = tcp.GetStream();
        _readTimeout = readTimeout;
    }

    public static async Task<ZkSession> OpenAsync(string address, int port, int? commKey, TimeClockOptions options, CancellationToken cancellationToken)
    {
        var tcp = new TcpClient { NoDelay = true };
        try
        {
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                connect.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, options.ConnectTimeoutSeconds)));
                try
                {
                    await tcp.ConnectAsync(address, port, connect.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeClockConnectionException($"hết thời gian chờ kết nối {address}:{port} (kiểm tra IP tĩnh trên máy, mạng LAN, cổng {port}).");
                }
                catch (SocketException ex)
                {
                    throw new TimeClockConnectionException($"không mở được {address}:{port} ({ex.SocketErrorCode}).", ex);
                }
            }
            var session = new ZkSession(tcp, TimeSpan.FromSeconds(Math.Max(5, options.ReadTimeoutSeconds)));
            await session.ConnectAsync(commKey, cancellationToken);
            return session;
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }

    private async Task ConnectAsync(int? commKey, CancellationToken cancellationToken)
    {
        var reply = await CommandAsync(CmdConnect, [], cancellationToken);
        _session = reply.Session;
        if (reply.Command == CmdAckUnauth)
        {
            reply = await CommandAsync(CmdAuth, MakeCommKey(commKey ?? 0, _session), cancellationToken);
            if (reply.Command != CmdAckOk)
                throw new TimeClockConnectionException(commKey is null
                    ? "máy yêu cầu mật khẩu kết nối (Comm Key) – nhập mật khẩu đã cài trên máy."
                    : "sai mật khẩu kết nối (Comm Key).");
        }
        else if (reply.Command != CmdAckOk)
        {
            throw new TimeClockConnectionException($"máy từ chối kết nối (mã {reply.Command}).");
        }
        _connected = true;
    }

    public async Task<TimeClockProbe> ProbeAsync(CancellationToken cancellationToken)
    {
        var serial = await OptionAsync("~SerialNumber", cancellationToken);
        if (string.IsNullOrWhiteSpace(serial)) throw new TimeClockConnectionException("máy không trả số serial.");
        var name = await OptionAsync("~DeviceName", cancellationToken);
        var platform = await OptionAsync("~Platform", cancellationToken);
        var version = await CommandAsync(CmdGetVersion, [], cancellationToken);
        var time = await CommandAsync(CmdGetTime, [], cancellationToken);
        var sizes = await CommandAsync(CmdGetFreeSizes, [], cancellationToken);
        int users = 0, records = 0;
        if (sizes.Command == CmdAckOk && sizes.Data.Length >= 40)
        {
            users = BinaryPrimitives.ReadInt32LittleEndian(sizes.Data.AsSpan(16, 4));
            records = BinaryPrimitives.ReadInt32LittleEndian(sizes.Data.AsSpan(32, 4));
        }
        return new TimeClockProbe(serial.Trim(), name, platform, version.Command == CmdAckOk ? Text(version.Data) : null,
            time.Command == CmdAckOk && time.Data.Length >= 4 ? DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(time.Data)) : null, users, records);
    }

    /// <summary>Đọc toàn bộ nhật ký chấm công trên máy (bản ghi 8, 16 hoặc 40 byte tùy dòng máy).</summary>
    public async Task<IReadOnlyList<TimeClockLog>> ReadAttendanceAsync(int users, int records, CancellationToken cancellationToken)
    {
        var data = await ReadWithBufferAsync(CmdAttLogRrq, 0, cancellationToken);
        if (data.Length < 4) return [];
        var total = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
        var body = data.AsSpan(4, Math.Min(total, data.Length - 4)).ToArray();
        var recordSize = records > 0 ? total / records : 0;
        var uidToPin = recordSize == 8 ? await ReadUsersAsync(users, cancellationToken) : null;
        var logs = new List<TimeClockLog>();
        for (var offset = 0; recordSize > 0 && offset + recordSize <= body.Length; offset += recordSize)
        {
            var r = body.AsSpan(offset, recordSize);
            switch (recordSize)
            {
                case 8:
                {
                    var uid = BinaryPrimitives.ReadUInt16LittleEndian(r);
                    var pin = uidToPin!.TryGetValue(uid, out var p) ? p : uid.ToString();
                    logs.Add(new TimeClockLog(pin, DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(r[3..])), r[2], r[7]));
                    break;
                }
                case 16:
                    logs.Add(new TimeClockLog(BinaryPrimitives.ReadUInt32LittleEndian(r).ToString(), DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(r[4..])),
                        r[8], r[9]));
                    break;
                default: // 40 byte: uid(2) user_id(24) status(1) time(4) punch(1) …
                    if (recordSize < 32) throw new TimeClockConnectionException($"định dạng nhật ký chấm công chưa hỗ trợ ({recordSize} byte/lượt).");
                    logs.Add(new TimeClockLog(Text(r.Slice(2, 24).ToArray()), DecodeTime(BinaryPrimitives.ReadUInt32LittleEndian(r[27..])), r[26], r[31]));
                    break;
            }
        }
        return logs;
    }

    /// <summary>Máy đời cũ (bản ghi 8 byte) chỉ ghi số thứ tự người dùng – đọc danh sách người dùng để ra mã người trên máy (PIN).</summary>
    private async Task<Dictionary<ushort, string>> ReadUsersAsync(int users, CancellationToken cancellationToken)
    {
        var map = new Dictionary<ushort, string>();
        if (users <= 0) return map;
        var data = await ReadWithBufferAsync(CmdUserTempRrq, FctUser, cancellationToken);
        if (data.Length < 4) return map;
        var total = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
        var size = total / users;
        for (var offset = 4; size >= 28 && offset + size <= Math.Min(data.Length, total + 4); offset += size)
        {
            var u = data.AsSpan(offset, size);
            var uid = BinaryPrimitives.ReadUInt16LittleEndian(u);
            map[uid] = size == 28 ? BinaryPrimitives.ReadUInt32LittleEndian(u[24..]).ToString() : Text(u.Slice(48, 24).ToArray());
        }
        return map;
    }

    private async Task<byte[]> ReadWithBufferAsync(ushort command, byte fct, CancellationToken cancellationToken)
    {
        var request = new byte[11];
        request[0] = 1;
        BinaryPrimitives.WriteInt16LittleEndian(request.AsSpan(1), (short)command);
        BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(3), fct);
        var reply = await CommandAsync(CmdPrepareBuffer, request, cancellationToken);
        if (reply.Command == CmdData) return reply.Data;
        if (reply.Command != CmdAckOk || reply.Data.Length < 5) throw new TimeClockConnectionException($"máy không hỗ trợ đọc dữ liệu (mã {reply.Command}).");
        var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(reply.Data.AsSpan(1));
        var result = new MemoryStream(size);
        for (var start = 0; start < size; start += MaxChunk)
            result.Write(await ReadChunkAsync(start, Math.Min(MaxChunk, size - start), cancellationToken));
        await CommandAsync(CmdFreeData, [], cancellationToken);
        return result.ToArray();
    }

    private async Task<byte[]> ReadChunkAsync(int start, int size, CancellationToken cancellationToken)
    {
        var request = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(request, start);
        BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(4), size);
        var reply = await CommandAsync(CmdReadBuffer, request, cancellationToken);
        if (reply.Command == CmdData) return reply.Data;
        if (reply.Command != CmdPrepareData) throw new TimeClockConnectionException($"máy trả lỗi khi đọc dữ liệu (mã {reply.Command}).");
        var expected = (int)BinaryPrimitives.ReadUInt32LittleEndian(reply.Data);
        var chunk = new MemoryStream(expected);
        while (chunk.Length < expected)
        {
            var packet = await ReceiveAsync(cancellationToken);
            if (packet.Command != CmdData) throw new TimeClockConnectionException($"gói dữ liệu không hợp lệ (mã {packet.Command}).");
            chunk.Write(packet.Data);
        }
        var ack = await ReceiveAsync(cancellationToken);
        if (ack.Command != CmdAckOk) throw new TimeClockConnectionException($"máy không xác nhận kết thúc dữ liệu (mã {ack.Command}).");
        return chunk.ToArray();
    }

    private async Task<string?> OptionAsync(string key, CancellationToken cancellationToken)
    {
        var reply = await CommandAsync(CmdOptionsRrq, Encoding.ASCII.GetBytes(key + "\0"), cancellationToken);
        if (reply.Command != CmdAckOk) return null;
        var text = Text(reply.Data);
        var eq = text.IndexOf('=');
        var value = eq >= 0 ? text[(eq + 1)..].Trim() : null;
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private async Task<Packet> CommandAsync(ushort command, byte[] data, CancellationToken cancellationToken)
    {
        await SendAsync(command, data, cancellationToken);
        return await ReceiveAsync(cancellationToken);
    }

    private async Task SendAsync(ushort command, byte[] data, CancellationToken cancellationToken)
    {
        _reply = (ushort)((_reply + 1) % ushort.MaxValue);
        var packet = BuildPacket(command, _session, _reply, data);
        using var timeout = Timeout(cancellationToken);
        await _stream.WriteAsync(packet, timeout.Token);
    }

    private async Task<Packet> ReceiveAsync(CancellationToken cancellationToken)
    {
        using var timeout = Timeout(cancellationToken);
        try
        {
            var top = new byte[8];
            await _stream.ReadExactlyAsync(top, timeout.Token);
            if (!top.AsSpan(0, 4).SequenceEqual(TcpMagic)) throw new TimeClockConnectionException("máy trả dữ liệu không đúng giao thức ZKTeco TCP.");
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(top.AsSpan(4));
            if (length is < 8 or > MaxPacket) throw new TimeClockConnectionException("gói dữ liệu từ máy có độ dài không hợp lệ.");
            var body = new byte[length];
            await _stream.ReadExactlyAsync(body, timeout.Token);
            var packet = new Packet(BinaryPrimitives.ReadUInt16LittleEndian(body), BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(4)),
                BinaryPrimitives.ReadUInt16LittleEndian(body.AsSpan(6)), body[8..]);
            _reply = packet.Reply;
            return packet;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeClockConnectionException("máy không phản hồi (hết thời gian chờ đọc).");
        }
        catch (Exception ex) when (ex is IOException or SocketException or EndOfStreamException)
        {
            throw new TimeClockConnectionException("mất kết nối với máy trong lúc đọc.", ex);
        }
    }

    private CancellationTokenSource Timeout(CancellationToken cancellationToken)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(_readTimeout);
        return cts;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_connected)
            {
                using var quick = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await SendAsync(CmdExit, [], quick.Token);
            }
        }
        catch
        {
            // Đóng phiên không thành công không ảnh hưởng dữ liệu đã đọc.
        }
        _tcp.Dispose();
    }

    internal sealed record Packet(ushort Command, ushort Session, ushort Reply, byte[] Data);

    /// <summary>Gói TCP: 50 50 82 7D + độ dài (4 byte) + [lệnh, checksum, phiên, số thứ tự] (mỗi trường 2 byte, little-endian) + dữ liệu.</summary>
    internal static byte[] BuildPacket(ushort command, ushort session, ushort reply, ReadOnlySpan<byte> data)
    {
        var body = new byte[8 + data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(body, command);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(4), session);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(6), reply);
        data.CopyTo(body.AsSpan(8));
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), Checksum(body));
        var packet = new byte[8 + body.Length];
        TcpMagic.CopyTo(packet, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(packet.AsSpan(4), (uint)body.Length);
        body.CopyTo(packet, 8);
        return packet;
    }

    /// <summary>Checksum của giao thức (cộng từng cặp byte, gấp theo 65535, lấy bù) – checksum đang là 0 khi tính.</summary>
    internal static ushort Checksum(ReadOnlySpan<byte> buffer)
    {
        long sum = 0;
        var i = 0;
        for (; i + 1 < buffer.Length; i += 2)
        {
            sum += buffer[i] | (buffer[i + 1] << 8);
            if (sum > ushort.MaxValue) sum -= ushort.MaxValue;
        }
        if (i < buffer.Length) sum += buffer[^1];
        while (sum > ushort.MaxValue) sum -= ushort.MaxValue;
        sum = ~sum;
        while (sum < 0) sum += ushort.MaxValue;
        return (ushort)sum;
    }

    /// <summary>Khóa xác thực từ mật khẩu kết nối (Comm Key) và mã phiên (thuật toán của máy ZKTeco).</summary>
    internal static byte[] MakeCommKey(int key, ushort session, byte ticks = 50)
    {
        uint k = 0;
        for (var i = 0; i < 32; i++) k = (key & (1 << i)) != 0 ? (k << 1) | 1 : k << 1;
        k = unchecked(k + session);
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, k);
        b[0] ^= (byte)'Z';
        b[1] ^= (byte)'K';
        b[2] ^= (byte)'S';
        b[3] ^= (byte)'O';
        byte[] swapped = [b[2], b[3], b[0], b[1]];
        return [(byte)(swapped[0] ^ ticks), (byte)(swapped[1] ^ ticks), ticks, (byte)(swapped[3] ^ ticks)];
    }

    /// <summary>Thời điểm mã hóa của máy: giây theo lịch 31 ngày/tháng, 12 tháng/năm, tính từ năm 2000 (giờ đồng hồ máy).</summary>
    internal static DateTime DecodeTime(uint t)
    {
        var second = (int)(t % 60); t /= 60;
        var minute = (int)(t % 60); t /= 60;
        var hour = (int)(t % 24); t /= 24;
        var day = (int)(t % 31) + 1; t /= 31;
        var month = (int)(t % 12) + 1; t /= 12;
        var year = (int)t + 2000;
        return new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)), hour, minute, second, DateTimeKind.Unspecified);
    }

    internal static uint EncodeTime(DateTime d) =>
        (uint)(((d.Year % 100) * 12 * 31 + (d.Month - 1) * 31 + d.Day - 1) * (24 * 60 * 60) + (d.Hour * 60 + d.Minute) * 60 + d.Second);

    private static string Text(byte[] data)
    {
        var end = Array.IndexOf(data, (byte)0);
        return Encoding.UTF8.GetString(data, 0, end < 0 ? data.Length : end).Trim();
    }
}
