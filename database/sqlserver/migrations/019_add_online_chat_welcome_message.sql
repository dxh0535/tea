IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.ConsultationSettings', 'OnlineChatWelcomeMessage') IS NULL
BEGIN
    ALTER TABLE dbo.ConsultationSettings
    ADD OnlineChatWelcomeMessage NVARCHAR(500) NOT NULL
        CONSTRAINT DF_ConsultationSettings_OnlineChatWelcomeMessage
        DEFAULT N'您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。';
END
GO

IF OBJECT_ID('dbo.ConsultationSettings', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.ConsultationSettings WHERE Id = 1)
BEGIN
    INSERT INTO dbo.ConsultationSettings (Id, LiveVideoEnabled, OnlineChatWelcomeMessage, UpdatedAt)
    VALUES (
        1,
        1,
        N'您好，我是在线食养顾问，已经收到您的咨询。您可以先描述症状、调理需求，或发送舌象图片/视频，我们会尽快为您服务。',
        SYSUTCDATETIME()
    );
END
GO
