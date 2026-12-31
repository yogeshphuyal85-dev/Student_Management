# CS6004 Coursework 1 · Milestone 1 report notes

The existing Coursework application runs Razor components inside a MAUI BlazorWebView. One teacher manages students, class groups, subjects and assessment definitions on the same installation. Marks entry, CGPA, dashboards and exports are outside this milestone.

The original report and draw.io files were absent from the checkout. Direct comparison was unavailable. The editable diagrams below describe the implemented system.

## Screen guide

| View | Arrangement and behaviour |
| --- | --- |
| Sign in | Centred teacher form with username, password and recovery link. Only an empty Teacher table after successful initialisation leads to setup. Setup and recovery show one code until acknowledged. |
| Account security | Protected form for current password, replacement and confirmation. Success returns to sign-in. Lock requires re-authentication. |
| Students | Add action, inactive filter and horizontally scrollable table with number, name, programme, semester, year, section and status. |
| Student profile | Photo, identity, current group, contacts and confirmed status change. Add and edit use a shared class picker with an inline class form. |
| Subjects | Choose or create a class, then manage code, title and credits. Removal requires confirmation and an empty assessment list. |
| Assessments | Subject heading, allocation bar, allocated and remaining weights, Draft or Ready state and a table with marks and percentage in separate columns. |

The signed-in header includes Students, Subjects, Account, Lock and Sign out. Profiles and assessments are selected views inside their respective pages. Successful authentication opens Students.

## Entity relationship diagram

```mermaid
erDiagram
    Teacher ||--o{ ClassGroup : owns
    ClassGroup ||--o{ Subject : offers
    Subject ||--o{ Assessment : contains
    Student ||--o{ Enrollment : has
    ClassGroup ||--o{ Enrollment : receives
    Teacher {
        INTEGER TeacherId PK
        TEXT Username UK
        TEXT PasswordHash
        TEXT RecoveryHash
    }
    ClassGroup {
        INTEGER ClassGroupId PK
        INTEGER TeacherId FK
        TEXT Programme
        INTEGER Semester
        TEXT AcademicYear
        TEXT Section
    }
    Student {
        INTEGER StudentId PK
        TEXT StudentNo UK
        TEXT FullName
        TEXT Email "optional"
        TEXT Phone "optional"
        BLOB Photo "optional"
        INTEGER IsActive
    }
    Enrollment {
        INTEGER EnrollmentId PK
        INTEGER StudentId FK
        INTEGER ClassGroupId FK
        INTEGER IsCurrent
    }
    Subject {
        INTEGER SubjectId PK
        INTEGER ClassGroupId FK
        TEXT Code
        TEXT Title
        INTEGER Credits
    }
    Assessment {
        INTEGER AssessmentId PK
        INTEGER SubjectId FK
        TEXT Name
        INTEGER MaxMarks
        INTEGER WeightPercent
    }
```

TeacherId is constrained to 1. Composite unique keys are ClassGroup(TeacherId, Programme, Semester, AcademicYear, Section), Enrollment(StudentId, ClassGroupId), Subject(ClassGroupId, Code) and Assessment(SubjectId, Name). All foreign keys restrict deletion. The database permits zero or one current enrolment per student through a partial unique index. The student service requires one on save. A return to a previous group reactivates its row. No dated movement log is stored.

## Teacher use cases

```plantuml
@startuml
left to right direction
actor Teacher
rectangle "Student Grade Management System" {
  usecase "Set up teacher account" as Setup
  usecase "Sign in or unlock" as Login
  usecase "Lock or sign out" as Exit
  usecase "Change password" as Change
  usecase "Reset with recovery code" as Reset
  usecase "Issue recovery code" as Issue
  usecase "Choose or create class" as Class
  usecase "Register or edit student" as Student
  usecase "View profile" as Profile
  usecase "Deactivate or reactivate" as Status
  usecase "Manage subjects" as Subject
  usecase "Manage assessments" as Assessment
  usecase "Check weight allocation" as Check
}
Teacher --> Setup
Teacher --> Login
Teacher --> Exit
Teacher --> Change
Teacher --> Reset
Teacher --> Student
Teacher --> Profile
Teacher --> Status
Teacher --> Subject
Teacher --> Assessment
Setup ..> Issue : <<include>>
Reset ..> Issue : <<include>>
Student ..> Class : <<include>>
Subject ..> Class : <<include>>
Assessment ..> Check : <<include>>
@enduml
```

## Implementation and sources

| Technology | Role |
| --- | --- |
| [.NET MAUI and BlazorWebView](https://learn.microsoft.com/en-us/dotnet/maui/user-interface/controls/blazorwebview) 11.0.0 | Native desktop host with Razor components and CSS. The existing targets are .NET 11 Windows, Android, iOS and Mac Catalyst. |
| [Microsoft.Data.Sqlite](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/transactions) 11.0.1 | Local relational storage, foreign keys and atomic writes. |
| [Dapper](https://github.com/DapperLib/Dapper) 2.1.100 | Parameter binding and mapping between query results and C# models. |
| [Microsoft.Extensions.Identity.Core](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.identity.passwordhasher-1) 11.0.1 | PasswordHasher for password and recovery hashes. Recovery uses 20 cryptographically random bytes. |
| [SkiaSharp](https://github.com/dotnet/SkiaSharp) 4.159.0 | Inspect dimensions and decode JPEG or PNG before re-encoding to a metadata-free PNG. Input and output are bounded at 2 MiB and dimensions at 2048 pixels per side. |
| Microsoft.Extensions.Logging.Debug 11.0.0 | Existing development logging provider. Database diagnostics use Debug.WriteLine. |
| [xUnit](https://xunit.net/) 2.9.3, runner 3.1.5, Microsoft.NET.Test.Sdk 18.13.0 | Repeatable .NET tests using production data files compiled into a sibling test project. |

## Persistence and report reconciliation

- [MAUI app data](https://learn.microsoft.com/en-us/dotnet/maui/platform-integration/storage/file-system-helpers) supplies the normal path through `Path.Combine(FileSystem.Current.AppDataDirectory, "grades.db3")`. A Debug-only GUID selects a temporary profile for deliberate testing. There is no fallback database.
- The startup gate waits for the initializer and teacher check. Migration 001 matches the supplied SQL. Only empty version 0 receives it. Version 1 is checked against complete CREATE definitions including checks, keys, indexes and triggers. Even differently formatted external definitions can be rejected. Unexpected databases need review. No upgrade was needed.
- Each operation opens a connection with foreign keys enabled. Student changes and enrolment changes commit together. Account recovery replaces both hashes atomically. After five failed verifications the process blocks attempts for 30 seconds. Restart clears the in-memory session and throttle. SQLite contents are not encrypted by the app.
- Check any report claims against the six tables above. Status is derived from IsActive or the assessment sum. Below 100% is Draft and 100% is Ready. An 80-mark project can contribute 40% while a 100-mark exam contributes 60%. Application checks and database triggers both enforce the limit.
- The repository does not establish visibility or authorship details for the report. Confirm visibility in GitHub settings. Add only genuine screenshots and the author's own reflection.
