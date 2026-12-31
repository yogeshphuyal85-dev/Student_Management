-- Migration 001. Run only on a new, empty database in a caller-owned transaction.
-- Enable foreign keys on every connection before starting the transaction.
CREATE TABLE Teacher (
    TeacherId INTEGER PRIMARY KEY CHECK(TeacherId=1),
    Username TEXT NOT NULL COLLATE NOCASE UNIQUE CHECK(length(trim(Username))>0),
    PasswordHash TEXT NOT NULL CHECK(length(PasswordHash)>0),
    RecoveryHash TEXT NOT NULL CHECK(length(RecoveryHash)>0)
);
CREATE TABLE ClassGroup (
    ClassGroupId INTEGER PRIMARY KEY,
    TeacherId INTEGER NOT NULL REFERENCES Teacher(TeacherId) ON DELETE RESTRICT,
    Programme TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Programme))>0),
    Semester INTEGER NOT NULL CHECK(typeof(Semester)='integer' AND Semester>0),
    AcademicYear TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(AcademicYear))>0),
    Section TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Section))>0),
    UNIQUE(TeacherId, Programme, Semester, AcademicYear, Section)
);
CREATE TABLE Student (
    StudentId INTEGER PRIMARY KEY,
    StudentNo TEXT NOT NULL COLLATE NOCASE UNIQUE CHECK(length(trim(StudentNo))>0),
    FullName TEXT NOT NULL CHECK(length(trim(FullName))>0),
    Email TEXT, Phone TEXT, Photo BLOB,
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK(IsActive IN (0,1))
);
CREATE TABLE Enrollment (
    EnrollmentId INTEGER PRIMARY KEY,
    StudentId INTEGER NOT NULL REFERENCES Student(StudentId) ON DELETE RESTRICT,
    ClassGroupId INTEGER NOT NULL REFERENCES ClassGroup(ClassGroupId) ON DELETE RESTRICT,
    IsCurrent INTEGER NOT NULL DEFAULT 1 CHECK(IsCurrent IN (0,1)),
    UNIQUE(StudentId, ClassGroupId)
);
CREATE UNIQUE INDEX UX_CurrentEnrollment ON Enrollment(StudentId) WHERE IsCurrent=1;
CREATE INDEX IX_Enrollment_Class ON Enrollment(ClassGroupId);
CREATE TABLE Subject (
    SubjectId INTEGER PRIMARY KEY,
    ClassGroupId INTEGER NOT NULL REFERENCES ClassGroup(ClassGroupId) ON DELETE RESTRICT,
    Code TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Code))>0),
    Title TEXT NOT NULL CHECK(length(trim(Title))>0),
    Credits INTEGER NOT NULL CHECK(typeof(Credits)='integer' AND Credits>0),
    UNIQUE(ClassGroupId, Code)
);
CREATE TABLE Assessment (
    AssessmentId INTEGER PRIMARY KEY,
    SubjectId INTEGER NOT NULL REFERENCES Subject(SubjectId) ON DELETE RESTRICT,
    Name TEXT NOT NULL COLLATE NOCASE CHECK(length(trim(Name))>0),
    MaxMarks INTEGER NOT NULL CHECK(typeof(MaxMarks)='integer' AND MaxMarks>0),
    WeightPercent INTEGER NOT NULL CHECK(typeof(WeightPercent)='integer' AND WeightPercent BETWEEN 1 AND 100),
    UNIQUE(SubjectId, Name)
);
CREATE TRIGGER LimitWeightInsert BEFORE INSERT ON Assessment
WHEN NEW.WeightPercent + (SELECT COALESCE(SUM(WeightPercent),0) FROM Assessment
    WHERE SubjectId=NEW.SubjectId)>100
BEGIN SELECT RAISE(ABORT,'Combined weight exceeds 100%'); END;
CREATE TRIGGER LimitWeightUpdate BEFORE UPDATE OF SubjectId, WeightPercent ON Assessment
WHEN NEW.WeightPercent + (SELECT COALESCE(SUM(WeightPercent),0) FROM Assessment
    WHERE SubjectId=NEW.SubjectId AND AssessmentId<>OLD.AssessmentId)>100
BEGIN SELECT RAISE(ABORT,'Combined weight exceeds 100%'); END;
PRAGMA user_version=1;