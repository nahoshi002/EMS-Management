using Ems.Modules.TimeAttendance.Application.Leaves;

namespace Ems.UnitTests.TimeAttendance;

public sealed class LeaveTypeNamesTests
{
    [Theory]
    [InlineData("Annual", "Phép năm")]
    [InlineData("sick", "Nghỉ ốm")]
    [InlineData("Unpaid", "Nghỉ không lương")]
    public void Default_codes_export_with_vietnamese_names(string code, string name) => Assert.Equal(name, LeaveTypeNames.Of(code));

    [Fact]
    public void Hospital_specific_codes_keep_their_code() => Assert.Equal("Maternity", LeaveTypeNames.Of("Maternity"));
}
