using UniFlow.Desktop.Config;
using UniFlow.Desktop.Models;
using UniFlow.Desktop.Services;
using Xunit;

namespace UniFlow.Desktop.Tests;

public sealed class CampusContractTests
{
    private static CampusUser MakeUser(string role, string universityId = "uy1") =>
        new("uid-123", "test@uniflow.edu", "Amira Nguema", "Amira", "Nguema", role, "active",
            universityId, "fs", "ict4d", "L2", "24A001");

    [Fact]
    public void MicrosoftStoreIdentityIsPreserved()
    {
        Assert.Equal("KERNELFORGE.Uniflowwork", AppConfig.StorePackageName);
        Assert.Equal("CN=200A91F7-4B15-441F-9332-83F216885B09", AppConfig.StorePublisher);
        Assert.Equal("KERNEL FORGE", AppConfig.StorePublisherDisplayName);
        Assert.Equal("KERNELFORGE.Uniflowwork_3wyzhk1x8xr0a", AppConfig.StorePackageFamilyName);
        Assert.Equal("9NGZKFGK98K6", AppConfig.StoreId);
        Assert.Equal("uniflow-d79e0", AppConfig.DefaultFirebaseProjectId);
    }

    [Fact]
    public void UnknownRoleNeverEscalatesPrivileges()
    {
        Assert.Equal("student", CampusContract.NormalizeRole("superadmin"));
        Assert.Equal("student", CampusContract.NormalizeRole("root"));
        Assert.Equal("student", CampusContract.NormalizeRole(null));
        Assert.Equal("admin", CampusContract.NormalizeRole("ADMIN"));
        Assert.Equal("teacher", CampusContract.NormalizeRole("teacher"));
    }

    [Fact]
    public void StudentQueriesEnforcePublishedAndSelfFilters()
    {
        var student = MakeUser("student");

        var courses = CampusContract.BuildQueryPlan("academic_courses", student);
        Assert.Contains(courses.Filters, f => f.Field == "universityId" && Equals(f.Value, "uy1"));
        Assert.Contains(courses.Filters, f => f.Field == "isPublished" && Equals(f.Value, true));

        var grades = CampusContract.BuildQueryPlan("academic_grades", student);
        Assert.Single(grades.Filters);
        Assert.Equal("studentUid", grades.Filters[0].Field);
        Assert.Equal("uid-123", grades.Filters[0].Value);

        var notifications = CampusContract.BuildQueryPlan("notifications", student);
        Assert.Single(notifications.Filters);
        Assert.Equal("recipientUid", notifications.Filters[0].Field);

        Assert.Throws<UnauthorizedAccessException>(() => CampusContract.BuildQueryPlan("users", student));
    }

    [Fact]
    public void StaffAndAdminQueriesMatchFirestoreRules()
    {
        var teacher = MakeUser("teacher");
        var admin = MakeUser("admin");

        Assert.Throws<UnauthorizedAccessException>(() => CampusContract.BuildQueryPlan("tuition_payments", teacher));
        Assert.Throws<UnauthorizedAccessException>(() => CampusContract.BuildQueryPlan("users", teacher));

        var adminDirectory = CampusContract.BuildQueryPlan("users", admin);
        Assert.Single(adminDirectory.Filters);
        Assert.Equal("universityId", adminDirectory.Filters[0].Field);

        var adminTuition = CampusContract.BuildQueryPlan("tuition_payments", admin);
        Assert.Single(adminTuition.Filters);
        Assert.Equal("universityId", adminTuition.Filters[0].Field);
    }

    [Fact]
    public void RejectsCollectionsOutsideCampusContract()
    {
        var admin = MakeUser("admin");
        Assert.Throws<InvalidOperationException>(() => CampusContract.BuildQueryPlan("legacy_courses", admin));
    }

    [Fact]
    public void StructuredQueryCapsLimitTo100()
    {
        var plan = CampusContract.BuildQueryPlan("academic_courses", MakeUser("student"));
        var json = CampusFirestoreService.BuildStructuredQuery(plan, limit: 500);
        Assert.Equal(100, json["structuredQuery"]!["limit"]!.GetValue<int>());
    }
}
