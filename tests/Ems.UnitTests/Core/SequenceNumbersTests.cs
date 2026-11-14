using Ems.BuildingBlocks.Application.Persistence;

namespace Ems.UnitTests.Core;

/// <summary>Số tự sinh theo ngày (phát hiện khi kiểm thử tải NFR-PERF-001, 2026-11-15): số kế tiếp sau số lớn nhất, không theo "đếm + 1".</summary>
public sealed class SequenceNumbersTests
{
    [Fact]
    public void Next_number_follows_the_highest_existing_number_of_the_prefix()
    {
        Assert.Equal(1, SequenceNumbers.Next([], "HS-20261115-"));
        // Có khoảng trống (vd mã tự đặt 005) → đếm + 1 sẽ trùng 003; lấy sau số lớn nhất.
        Assert.Equal(6, SequenceNumbers.Next(["HS-20261115-0001", "HS-20261115-0005"], "HS-20261115-"));
        Assert.Equal(1000, SequenceNumbers.Next(["VB-20261115-999"], "VB-20261115-")); // vượt 3 chữ số vẫn đúng thứ tự số
        Assert.Equal(3, SequenceNumbers.Next(["VB-20261115-002", "VB-20261115-ABC", "VB-20261115-"], "VB-20261115-")); // phần không phải số bỏ qua
    }
}
