SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConsultationSettings (
        Id INT NOT NULL PRIMARY KEY CONSTRAINT DF_ConsultationSettings_Id DEFAULT 1,
        LiveVideoEnabled BIT NOT NULL CONSTRAINT DF_ConsultationSettings_LiveVideoEnabled DEFAULT 1,
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConsultationSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.ConsultationSettings', 'LiveVideoEnabled') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSettings
    ADD LiveVideoEnabled BIT NOT NULL CONSTRAINT DF_ConsultationSettings_LiveVideoEnabled DEFAULT 1;
END
GO

IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.ConsultationSettings', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSettings
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConsultationSettings_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.ConsultationSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.ConsultationSettings (Id, LiveVideoEnabled, UpdatedAt)
    VALUES (1, 1, SYSUTCDATETIME());
END
GO
