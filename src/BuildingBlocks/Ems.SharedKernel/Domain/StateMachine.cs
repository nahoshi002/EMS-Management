using Ems.SharedKernel.Results;

namespace Ems.SharedKernel.Domain;

/// <summary>
/// Máy trạng thái khai báo (AGENTS.md quy tắc 3): chỉ cho phép các chuyển đã liệt kê;
/// chuyển bị chặn ném lỗi Conflict (409) mã <c>{prefix}_INVALID_STATUS_TRANSITION</c>.
/// </summary>
public sealed class StateMachine<TState>(string errorPrefix) where TState : struct, Enum
{
    private readonly Dictionary<TState, HashSet<TState>> _transitions = [];

    public StateMachine<TState> Allow(TState from, params TState[] to)
    {
        if (!_transitions.TryGetValue(from, out var targets)) _transitions[from] = targets = [];
        targets.UnionWith(to);
        return this;
    }

    public bool CanMove(TState from, TState to) => _transitions.TryGetValue(from, out var targets) && targets.Contains(to);

    /// <summary>Trả trạng thái mới nếu được phép, ngược lại ném <see cref="DomainException"/>.</summary>
    public TState Move(TState from, TState to) =>
        CanMove(from, to)
            ? to
            : throw new DomainException(Error.Conflict(
                $"{errorPrefix}_INVALID_STATUS_TRANSITION",
                Texts.F("Không thể chuyển trạng thái từ {0} sang {1}.", from, to)));
}
