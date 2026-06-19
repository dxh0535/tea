SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MemberHomeSettings', 'BrandLogoImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.MemberHomeSettings
    ADD BrandLogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_MemberHomeSettings_BrandLogoImageUrl DEFAULT '';
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MemberHomeSettings', 'BrandName') IS NULL
BEGIN
    ALTER TABLE dbo.MemberHomeSettings
    ADD BrandName NVARCHAR(30) NOT NULL CONSTRAINT DF_MemberHomeSettings_BrandName DEFAULT N'一方食养馆';
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.MemberHomeSettings', 'BrandDescription') IS NULL
BEGIN
    ALTER TABLE dbo.MemberHomeSettings
    ADD BrandDescription NVARCHAR(60) NOT NULL CONSTRAINT DF_MemberHomeSettings_BrandDescription DEFAULT N'一人一方 · 药膳食养会员制';
END
GO

IF OBJECT_ID('dbo.MemberHomeSettings', 'U') IS NOT NULL
BEGIN
    UPDATE dbo.MemberHomeSettings
    SET BrandLogoImageUrl = ISNULL(BrandLogoImageUrl, N''),
        BrandName = CASE WHEN LTRIM(RTRIM(ISNULL(BrandName, N''))) = N'' THEN N'一方食养馆' ELSE BrandName END,
        BrandDescription = CASE WHEN LTRIM(RTRIM(ISNULL(BrandDescription, N''))) = N'' THEN N'一人一方 · 药膳食养会员制' ELSE BrandDescription END;
END
GO
