using Ems.SharedKernel.Results;

namespace Ems.SharedKernel.Domain;

/// <summary>
/// Ném ra từ entity khi bất biến bị vi phạm (vd chuyển trạng thái không hợp lệ).
/// Pipeline của Application đổi thành <see cref="Result"/> thất bại; API trả ProblemDetails có <c>errorCode</c>.
/// </summary>
public sealed class DomainException(Error error) : Exception(error.Message)
{
    public Error Error { get; } = error;
}
