IF OBJECT_ID('dbo.ConstitutionTestRecords', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConstitutionTestRecords (
        Id NVARCHAR(80) NOT NULL CONSTRAINT PK_ConstitutionTestRecords PRIMARY KEY,
        MemberId NVARCHAR(50) NOT NULL,
        TotalScoreJson NVARCHAR(MAX) NOT NULL,
        BaseScoreJson NVARCHAR(MAX) NOT NULL,
        ConfirmScoreJson NVARCHAR(MAX) NOT NULL,
        MainConstitutionCode NVARCHAR(20) NOT NULL,
        MainConstitutionName NVARCHAR(40) NOT NULL,
        MixedConstitutionCodesJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_ConstitutionTestRecords_MixedCodes DEFAULT N'[]',
        TendencyConstitutionCodesJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_ConstitutionTestRecords_TendencyCodes DEFAULT N'[]',
        ConfidenceLevel NVARCHAR(20) NOT NULL,
        ConfidenceText NVARCHAR(300) NOT NULL,
        RepeatedWithin30Days BIT NOT NULL CONSTRAINT DF_ConstitutionTestRecords_Repeated DEFAULT 0,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConstitutionTestRecords_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_ConstitutionTestRecords_Members FOREIGN KEY (MemberId) REFERENCES dbo.Members(Id)
    );
END
GO

IF OBJECT_ID('dbo.ConstitutionTestAnswers', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConstitutionTestAnswers (
        Id NVARCHAR(80) NOT NULL CONSTRAINT PK_ConstitutionTestAnswers PRIMARY KEY,
        TestRecordId NVARCHAR(80) NOT NULL,
        QuestionId NVARCHAR(40) NOT NULL,
        QuestionType NVARCHAR(20) NOT NULL,
        OptionKey NVARCHAR(20) NOT NULL,
        ScoreMapJson NVARCHAR(MAX) NOT NULL,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConstitutionTestAnswers_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_ConstitutionTestAnswers_Record FOREIGN KEY (TestRecordId) REFERENCES dbo.ConstitutionTestRecords(Id) ON DELETE CASCADE
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConstitutionTestRecords_Member_CreatedAt' AND object_id = OBJECT_ID(N'dbo.ConstitutionTestRecords'))
BEGIN
    CREATE INDEX IX_ConstitutionTestRecords_Member_CreatedAt
        ON dbo.ConstitutionTestRecords(MemberId, CreatedAt DESC, Id);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConstitutionTestRecords_MainConstitution' AND object_id = OBJECT_ID(N'dbo.ConstitutionTestRecords'))
BEGIN
    CREATE INDEX IX_ConstitutionTestRecords_MainConstitution
        ON dbo.ConstitutionTestRecords(MainConstitutionCode, CreatedAt DESC);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConstitutionTestAnswers_Record' AND object_id = OBJECT_ID(N'dbo.ConstitutionTestAnswers'))
BEGIN
    CREATE INDEX IX_ConstitutionTestAnswers_Record
        ON dbo.ConstitutionTestAnswers(TestRecordId, CreatedAt, Id);
END
GO
