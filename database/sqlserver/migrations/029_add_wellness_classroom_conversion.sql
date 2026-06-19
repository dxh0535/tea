SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.WellnessClassroomContents', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.WellnessClassroomContents', 'RecommendationCopy') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomContents
    ADD RecommendationCopy NVARCHAR(500) NOT NULL
        CONSTRAINT DF_WellnessClassroomContents_RecommendationCopy DEFAULT N'';
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentProducts', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContentProducts (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContentProducts PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContentProducts_TenantId DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        ProductId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomContentProducts_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContentProducts_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomContentProducts_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomContentProducts_Product FOREIGN KEY (ProductId) REFERENCES dbo.Products(Id)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentSolutions', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomContentSolutions (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomContentSolutions PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomContentSolutions_TenantId DEFAULT N'default',
        ContentId NVARCHAR(50) NOT NULL,
        SolutionId NVARCHAR(50) NOT NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_WellnessClassroomContentSolutions_SortOrder DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomContentSolutions_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomContentSolutions_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomContentSolutions_Solution FOREIGN KEY (SolutionId) REFERENCES dbo.TeaTreatmentSolutions(Id)
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomConversionEvents', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.WellnessClassroomConversionEvents (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_WellnessClassroomConversionEvents PRIMARY KEY,
        TenantId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_TenantId DEFAULT N'default',
        MemberId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_MemberId DEFAULT N'',
        ContentId NVARCHAR(50) NULL,
        TopicId NVARCHAR(50) NULL,
        EventType NVARCHAR(20) NOT NULL,
        TargetId NVARCHAR(50) NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_TargetId DEFAULT N'',
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_WellnessClassroomConversionEvents_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_WellnessClassroomConversionEvents_Content FOREIGN KEY (ContentId) REFERENCES dbo.WellnessClassroomContents(Id),
        CONSTRAINT FK_WellnessClassroomConversionEvents_Topic FOREIGN KEY (TopicId) REFERENCES dbo.WellnessClassroomTopics(Id),
        CONSTRAINT CK_WellnessClassroomConversionEvents_EventType CHECK (EventType IN (N'consult', N'plan', N'product', N'solution'))
    );
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentProducts', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomContentProducts_Content_Product' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomContentProducts'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomContentProducts_Content_Product
        ON dbo.WellnessClassroomContentProducts(ContentId, ProductId);
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentSolutions', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_WellnessClassroomContentSolutions_Content_Solution' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomContentSolutions'))
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomContentSolutions_Content_Solution
        ON dbo.WellnessClassroomContentSolutions(ContentId, SolutionId);
END
GO

IF OBJECT_ID('dbo.WellnessClassroomConversionEvents', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WellnessClassroomConversionEvents_Dashboard' AND object_id = OBJECT_ID(N'dbo.WellnessClassroomConversionEvents'))
BEGIN
    CREATE INDEX IX_WellnessClassroomConversionEvents_Dashboard
        ON dbo.WellnessClassroomConversionEvents(TenantId, EventType, CreatedAt DESC);
END
GO
