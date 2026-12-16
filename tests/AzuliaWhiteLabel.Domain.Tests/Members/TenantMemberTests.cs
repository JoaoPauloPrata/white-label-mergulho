using AzuliaWhiteLabel.Domain.Access;
using AzuliaWhiteLabel.Domain.Members;

namespace AzuliaWhiteLabel.Domain.Tests.Members;

public class TenantMemberTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid SchoolA = Guid.NewGuid();
    private static readonly Guid SchoolB = Guid.NewGuid();

    [Fact]
    public void Member_can_hold_different_roles_in_different_schools()
    {
        var member = TenantMember.Create(Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.True(member.JoinSchool(SchoolA, SchoolRole.Teacher, false, Now).IsSuccess);
        Assert.True(member.JoinSchool(SchoolB, SchoolRole.Manager, false, Now).IsSuccess);

        Assert.Equal([SchoolRole.Teacher, SchoolRole.Manager], member.Schools.Select(s => s.Role));
    }

    [Fact]
    public void Joining_the_same_school_twice_is_a_conflict()
    {
        var member = TenantMember.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        member.JoinSchool(SchoolA, SchoolRole.Teacher, false, Now);

        Assert.Equal(MemberErrors.AlreadyInSchool, member.JoinSchool(SchoolA, SchoolRole.Manager, false, Now).Error);
    }

    [Fact]
    public void Leaving_keeps_the_record_and_joining_again_reactivates_it()
    {
        var member = TenantMember.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        member.JoinSchool(SchoolA, SchoolRole.Teacher, false, Now);

        Assert.True(member.LeaveSchool(SchoolA, Now).IsSuccess);
        Assert.False(member.Schools.Single().IsActive);
        Assert.Equal(MemberErrors.NotInSchool, member.LeaveSchool(SchoolA, Now).Error);

        Assert.True(member.JoinSchool(SchoolA, SchoolRole.Coordinator, true, Now).IsSuccess);
        Assert.Equal(new SchoolMembership(SchoolA, SchoolRole.Coordinator, true, true), member.Schools.Single());
    }

    [Fact]
    public void Sees_all_classes_only_applies_to_coordinators()
    {
        var member = TenantMember.Create(Guid.NewGuid(), Guid.NewGuid(), Now);
        member.JoinSchool(SchoolA, SchoolRole.Teacher, seesAllClasses: true, Now);

        Assert.False(member.Schools.Single().SeesAllClasses);
    }
}
