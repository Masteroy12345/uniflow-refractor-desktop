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
    public void StructuredQueryCapsByCollection()
    {
        var plan = CampusContract.BuildQueryPlan("academic_courses", MakeUser("student"));
        var json = CampusFirestoreService.BuildStructuredQuery(plan, limit: 500);
        Assert.Equal(500, json["structuredQuery"]!["limit"]!.GetValue<int>());
        Assert.Equal(2500, CampusFirestoreService.MaxLimitForCollection("academic_schedules"));
        Assert.Equal(2500, CampusFirestoreService.MaxLimitForCollection("academic_courses"));
        Assert.Equal(250, CampusFirestoreService.MaxLimitForCollection("classrooms"));
        Assert.Equal(100, CampusFirestoreService.MaxLimitForCollection("academic_grades"));
    }

    [Fact]
    public void WeeklyMatrixKeepsDynamicSlotsIncludingIct4dMorning()
    {
        CampusRow Row(string id, string day, string start, string end) => new(id, id, "", null,
            new Dictionary<string, string> { ["day"] = day, ["startsAt"] = start, ["endsAt"] = end, ["courseCode"] = id });
        var rows = new[] { Row("ICT4D", "Lundi", "08:00", "11:00"), Row("SIGL", "Mardi", "09h00", "12h00"), Row("ENR", "Jeudi", "14:00", "16:00") };
        var matrix = CampusTableHelper.BuildWeeklyMatrix(rows);
        Assert.Equal(3, matrix.Count);
        Assert.Contains(matrix, slot => slot.TimeRange == "08:00–11:00" && slot.Lundi.Count == 1);
        Assert.Equal(3, matrix.Sum(slot => slot.Lundi.Count + slot.Mardi.Count + slot.Mercredi.Count + slot.Jeudi.Count + slot.Vendredi.Count + slot.Samedi.Count));
    }

    [Fact]
    public void SortRowsOrdersScheduleAndNumericCapacity()
    {
        CampusRow Row(string id, string day, string start, string capacity) => new(id, id, "", null,
            new Dictionary<string, string> { ["day"] = day, ["startsAt"] = start, ["endsAt"] = "12:00", ["capacity"] = capacity });
        var rows = new[] { Row("late", "Mardi", "08:00", "100"), Row("early", "Lundi", "10:00", "20"), Row("first", "Lundi", "08:00", "5") };
        Assert.Equal(new[] { "first", "early", "late" }, CampusTableHelper.SortRows(rows, "schedule", false).Select(r => r.Id));
        Assert.Equal(new[] { "first", "early", "late" }, CampusTableHelper.SortRows(rows, "capacity", false).Select(r => r.Id));
        Assert.Equal(new[] { "late", "early", "first" }, CampusTableHelper.SortRows(rows, "capacity", true).Select(r => r.Id));
    }

    [Fact]
    public void StatusToneClassificationMatchesDesignSystem()
    {
        Assert.Equal(StatusTone.Success, CampusContract.ClassifyStatus("active"));
        Assert.Equal(StatusTone.Success, CampusContract.ClassifyStatus("PAID"));
        Assert.Equal(StatusTone.Warning, CampusContract.ClassifyStatus("pending"));
        Assert.Equal(StatusTone.Danger, CampusContract.ClassifyStatus("suspended"));
        Assert.Equal(StatusTone.Neutral, CampusContract.ClassifyStatus("archived"));
    }

    [Fact]
    public void CampusRowDisplayFieldsExcludeReservedKeysAndCapAtSix()
    {
        var fields = new Dictionary<string, string>
        {
            ["uid"] = "secret",
            ["universityId"] = "uy1",
            ["title"] = "Algorithmique",
            ["code"] = "INF201",
            ["credits"] = "6",
            ["semester"] = "S1",
            ["room"] = "Amphi 100",
            ["teacher"] = "Dr. Mbarga",
            ["day"] = "Lundi",
            ["extra"] = "IgnoredBecauseCap6"
        };
        var row = new CampusRow("doc-1", "Algorithmique", "INF201", "published", fields);

        Assert.True(row.IsSuccessStatus);
        Assert.True(row.HasDisplayFields);
        Assert.Equal(6, row.DisplayFields.Count);
        Assert.DoesNotContain(row.DisplayFields, kv => kv.Key == "uid" || kv.Key == "universityId" || kv.Key == "title");
    }

    [Fact]
    public void AdminUserPatchSanitizesOnlyAllowedFields()
    {
        foreach (var key in new[] { "universityId", "uid", "email" })
            Assert.Throws<ArgumentException>(() => AdminValidationRules.SanitizeUserPatch(new Dictionary<string, object> { [key] = "x" }));
        Assert.Throws<ArgumentException>(() => AdminValidationRules.SanitizeUserPatch(new Dictionary<string, object> { ["role"] = "root" }));
        var clean = AdminValidationRules.SanitizeUserPatch(new Dictionary<string, object> { ["role"] = " ADMIN ", ["status"] = " ACTIVE ", ["facultyId"] = "fs", ["programId"] = "ICT4D", ["level"] = "L2", ["studentNumber"] = "A1" });
        Assert.Equal("admin", clean["role"]); Assert.Equal("active", clean["status"]);
        Assert.Equal("fs", clean["facultyId"]); Assert.Equal("ICT4D", clean["programId"]); Assert.Equal("L2", clean["level"]); Assert.Equal("A1", clean["studentNumber"]);
    }

    [Fact]
    public void AdminPatchBlocksSelfEscalationAndUnpublishingProtectedCollections()
    {
        Assert.Throws<InvalidOperationException>(() => AdminValidationRules.ValidatePatchForCollection("users", "self", new Dictionary<string, object> { ["role"] = "admin" }, "self"));
        Assert.Throws<InvalidOperationException>(() => AdminValidationRules.ValidatePatchForCollection("users", "other", new Dictionary<string, object> { ["status"] = "suspended" }, "self", "self"));
        foreach (var collection in new[] { "scholarships", "academic_library" })
            Assert.Throws<ArgumentException>(() => AdminValidationRules.ValidatePatchForCollection(collection, "doc", new Dictionary<string, object> { ["isPublished"] = false }, "admin"));
    }

    [Fact]
    public void ValidationRecognizesRestBooleanLabelsAndPublicationActions()
    {
        CampusRow Row(string published) => new("doc", "Cours", "", "published", new Dictionary<string, string> { ["isPublished"] = published });
        var unpublished = Row("Non"); var published = Row("Oui");
        Assert.True(AdminValidationRules.IsPending(unpublished, "academic_schedules"));
        Assert.False(AdminValidationRules.IsPending(published, "academic_courses"));
        Assert.Contains(AdminValidationRules.GetActions("academic_schedules", unpublished, "teacher", "t"), a => a.Label == "Publier");
        Assert.Contains(AdminValidationRules.GetActions("academic_courses", published, "teacher", "t"), a => a.Label == "Dépublier");
    }

    [Fact]
    public void BuildPatchUrlContainsEveryUpdateMaskAndApiKey()
    {
        var url = CampusFirestoreService.BuildPatchUrl("project", "users", "doc", new[] { "role", "status", "role" }, "api key");
        Assert.Contains("updateMask.fieldPaths=role", url); Assert.Contains("updateMask.fieldPaths=status", url);
        Assert.Contains("updateMask.fieldPaths=updatedAt", url); Assert.Contains("key=api%20key", url);
    }
}
