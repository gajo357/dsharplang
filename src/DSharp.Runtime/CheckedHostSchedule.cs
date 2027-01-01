namespace DSharp.Runtime;

// The trusted embedding projects the compiler's checked metadata onto the
// concrete actor and input types. Descriptors alone do not register schedules.
internal sealed record CheckedHostCronDescriptor(string Name, Type ActorType, Type MessageType, string Expression);

internal sealed record CheckedHostSchedule(string Name, string Revision, string Target, string PublicTargetId,
    Type ActorType, string DescriptorName, object Message, DateTimeOffset ActivatedAt, ScheduleRecoveryPolicy RecoveryPolicy)
{
    internal string? ZoneName { get; init; }
    internal ScheduleRuleSnapshot? Rules { get; init; }
    internal ScheduleCalendarIdentity? ExpectedCalendar { get; init; }
}

internal sealed record CheckedHostScheduleSet(string ApplicationId, ITargetedIntakeStore Store,
    IReadOnlyList<CheckedHostSchedule> Declarations);

internal sealed record FrozenHostSchedule(string ApplicationId, string Name, string Revision,
    CheckedHostCronDescriptor Descriptor, ScheduleCalendar Calendar, ScheduleRecoveryPolicy RecoveryPolicy,
    DateTimeOffset ActivatedAt, string PublicTargetId, string ImplementationId, JsonContractPayload Message);
