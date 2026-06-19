IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'OrderType') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD OrderType NVARCHAR(40) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_OrderType DEFAULT N'';
END
GO

UPDATE dbo.WellnessClassroomPurchaseOrders
SET OrderType = CASE
    WHEN PurchaseType = N'content' THEN N'classroom_content'
    WHEN PurchaseType = N'topic' THEN N'classroom_topic'
    ELSE OrderType
END
WHERE OrderType = N'';
GO

IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'PaymentChannel') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD PaymentChannel NVARCHAR(40) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_PaymentChannel DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'WechatOutTradeNo') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD WechatOutTradeNo NVARCHAR(64) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatOutTradeNo DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'WechatPrepayId') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD WechatPrepayId NVARCHAR(128) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatPrepayId DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'WechatTransactionId') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD WechatTransactionId NVARCHAR(128) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatTransactionId DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'WechatPayStatus') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD WechatPayStatus NVARCHAR(40) NOT NULL CONSTRAINT DF_WellnessClassroomPurchaseOrders_WechatPayStatus DEFAULT N'';
END
GO

IF COL_LENGTH('dbo.WellnessClassroomPurchaseOrders', 'WechatPaidAt') IS NULL
BEGIN
    ALTER TABLE dbo.WellnessClassroomPurchaseOrders
        ADD WechatPaidAt DATETIME2 NULL;
END
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = 'UX_WellnessClassroomPurchaseOrders_WechatOutTradeNo'
      AND object_id = OBJECT_ID('dbo.WellnessClassroomPurchaseOrders')
)
BEGIN
    CREATE UNIQUE INDEX UX_WellnessClassroomPurchaseOrders_WechatOutTradeNo
        ON dbo.WellnessClassroomPurchaseOrders (WechatOutTradeNo)
        WHERE WechatOutTradeNo <> N'';
END
GO
