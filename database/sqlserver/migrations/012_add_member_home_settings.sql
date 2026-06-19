SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.MemberHomeSettings (
        Id INT NOT NULL CONSTRAINT PK_MemberHomeSettings PRIMARY KEY,
        BackgroundImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_MemberHomeSettings_BackgroundImageUrl DEFAULT '/assets/member-home-bg.svg',
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MemberHomeSettings_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MemberHomeSettings', 'BackgroundImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.MemberHomeSettings
    ADD BackgroundImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_MemberHomeSettings_BackgroundImageUrl DEFAULT '/assets/member-home-bg.svg';
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MemberHomeSettings', 'UpdatedAt') IS NULL
BEGIN
    ALTER TABLE dbo.MemberHomeSettings
    ADD UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_MemberHomeSettings_UpdatedAt DEFAULT SYSUTCDATETIME();
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.MemberHomeSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.MemberHomeSettings (Id, BackgroundImageUrl, UpdatedAt)
    VALUES (1, N'/assets/member-home-bg.svg', SYSUTCDATETIME());
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
BEGIN
    UPDATE dbo.MemberHomeSettings
    SET BackgroundImageUrl = N'/assets/member-home-bg.svg'
    WHERE BackgroundImageUrl IS NULL OR LTRIM(RTRIM(BackgroundImageUrl)) = N'';
END
GO
