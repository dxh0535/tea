SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.CustomerFeedbackMedia', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CustomerFeedbackMedia', 'MediaStage') IS NULL
BEGIN
    ALTER TABLE dbo.CustomerFeedbackMedia
    ADD MediaStage NVARCHAR(20) NOT NULL CONSTRAINT DF_CustomerFeedbackMedia_MediaStage DEFAULT 'before';
END
GO

IF OBJECT_ID('dbo.CustomerFeedbackMedia', 'U') IS NOT NULL
BEGIN
    UPDATE dbo.CustomerFeedbackMedia
    SET MediaStage = 'before'
    WHERE MediaStage IS NULL OR LTRIM(RTRIM(MediaStage)) = '';
END
GO
