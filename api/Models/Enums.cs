using System.Text.Json.Serialization;
using NpgsqlTypes;

namespace Api.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum StatusEnum
{
    [PgName("Active")]
    Active,

    [PgName("Resolved")]
    Resolved
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReminderTypeEnum
{
    [PgName("PreDose")]
    PreDose,

    [PgName("DoseTime")]
    DoseTime,

    [PgName("PatientFollowUp")]
    PatientFollowUp,

    [PgName("BuddyAlert")]
    BuddyAlert,

    [PgName("DoctorAlert")]
    DoctorAlert
}

public static class AppRoles
{
    public const string Doctor = "Doctor";
    public const string Patient = "Patient";
    public const string Buddy = "Buddy";
    public const string Admin = "Admin";

    public static readonly string[] All = [Doctor, Patient, Buddy, Admin];
    public static readonly string[] SelfRegistrable = [Patient, Buddy];
    public static readonly string[] Privileged = [Doctor, Admin];
}
