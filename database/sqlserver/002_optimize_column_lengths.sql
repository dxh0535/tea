SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

/*
    数据库字段长度与金额精度安全优化脚本。

    执行策略：
    1. 先统计现有数据最大长度 / 最大金额。
    2. 任一字段超过目标长度或精度时立即停止，不截断数据。
    3. 检查通过后再 ALTER COLUMN。

    保留 NVARCHAR(MAX)：
    - dbo.AppState.JsonContent：平台状态大 JSON。
    - dbo.SignalMessages.PayloadJson：WebRTC/信令 payload 可能超过 4000 字符。

    注意：
    - 本脚本不收缩主键/外键 ID 字段，Id / MemberId / SessionId / ProductId 等继续保持 NVARCHAR(50)。
*/

SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @StringColumns TABLE (
        SchemaName SYSNAME NOT NULL,
        TableName SYSNAME NOT NULL,
        ColumnName SYSNAME NOT NULL,
        MaxLength INT NOT NULL
    );

    INSERT INTO @StringColumns (SchemaName, TableName, ColumnName, MaxLength)
    VALUES
        (N'dbo', N'Members', N'Name', 60),
        (N'dbo', N'Members', N'Phone', 20),
        (N'dbo', N'Members', N'Gender', 10),
        (N'dbo', N'Members', N'Birthday', 10),
        (N'dbo', N'Members', N'PromotionRole', 32),
        (N'dbo', N'Members', N'PromotionStatus', 32),
        (N'dbo', N'Members', N'CityName', 60),
        (N'dbo', N'Members', N'WechatOpenId', 64),
        (N'dbo', N'Members', N'WechatUnionId', 64),
        (N'dbo', N'Members', N'WechatNickname', 80),
        (N'dbo', N'Members', N'WechatAvatarUrl', 500),
        (N'dbo', N'Members', N'Role', 32),
        (N'dbo', N'MembershipLevels', N'Label', 60),
        (N'dbo', N'MembershipLevels', N'Benefits', 300),
        (N'dbo', N'MemberCategoryDiscounts', N'CategoryLabel', 60),
        (N'dbo', N'PromotionApplications', N'ApplicationType', 32),
        (N'dbo', N'PromotionApplications', N'CityName', 60),
        (N'dbo', N'PromotionApplications', N'Reason', 300),
        (N'dbo', N'PromotionApplications', N'Status', 32),
        (N'dbo', N'PromotionApplications', N'ReviewNote', 300),
        (N'dbo', N'CommissionSettlements', N'Status', 32),
        (N'dbo', N'WalletTransactions', N'Type', 32),
        (N'dbo', N'WalletTransactions', N'Direction', 32),
        (N'dbo', N'WalletTransactions', N'ReferenceType', 32),
        (N'dbo', N'WalletTransactions', N'Remark', 300),
        (N'dbo', N'CommissionRecords', N'BeneficiaryRole', 32),
        (N'dbo', N'CommissionRecords', N'CityName', 60),
        (N'dbo', N'CommissionRecords', N'Status', 32),
        (N'dbo', N'PointRecords', N'Status', 32),
        (N'dbo', N'Consultants', N'Name', 60),
        (N'dbo', N'Consultants', N'Role', 32),
        (N'dbo', N'Consultants', N'Status', 32),
        (N'dbo', N'AdminUsers', N'Name', 60),
        (N'dbo', N'AdminUsers', N'Role', 32),
        (N'dbo', N'SyndromeCategories', N'Name', 60),
        (N'dbo', N'SyndromeCategories', N'Description', 200),
        (N'dbo', N'SyndromeCategories', N'FunctionDescriptionHtml', 2000),
        (N'dbo', N'SyndromeChildCategories', N'Name', 60),
        (N'dbo', N'SyndromeChildCategories', N'Description', 200),
        (N'dbo', N'SyndromeChildCategories', N'TongueImageUrl', 500),
        (N'dbo', N'SyndromeChildCategories', N'TongueDescription', 500),
        (N'dbo', N'ExtraSymptoms', N'Name', 60),
        (N'dbo', N'ExtraSymptoms', N'Remark', 300),
        (N'dbo', N'CommonSymptoms', N'Name', 60),
        (N'dbo', N'CommonSymptoms', N'Remark', 300),
        (N'dbo', N'Products', N'Name', 60),
        (N'dbo', N'Products', N'SuitableFor', 300),
        (N'dbo', N'Products', N'Contraindications', 300),
        (N'dbo', N'ProductMedia', N'MediaType', 32),
        (N'dbo', N'ProductMedia', N'StorageUrl', 500),
        (N'dbo', N'ConsultationSessions', N'ServiceMode', 32),
        (N'dbo', N'ConsultationSessions', N'IntakeNotes', 1000),
        (N'dbo', N'ConsultationSessions', N'Status', 32),
        (N'dbo', N'ConsultationSessions', N'RecordingStatus', 32),
        (N'dbo', N'DiagnosisRecords', N'ExtraSymptoms', 1000),
        (N'dbo', N'DiagnosisRecords', N'OtherIssues', 1000),
        (N'dbo', N'DiagnosisRecords', N'ConsultantNotes', 1000),
        (N'dbo', N'SubmittedSymptomRecords', N'PrimaryName', 60),
        (N'dbo', N'SubmittedSymptomRecords', N'SecondaryName', 60),
        (N'dbo', N'SubmittedSymptomRecords', N'SubmittedAt', 32),
        (N'dbo', N'SubmittedSymptomRecordItems', N'Symptom', 60),
        (N'dbo', N'TherapyPlans', N'Precautions', 1000),
        (N'dbo', N'PlanItems', N'ProductName', 60),
        (N'dbo', N'PlanItems', N'ProductRole', 32),
        (N'dbo', N'PaymentOrders', N'MemberLevelLabel', 60),
        (N'dbo', N'PaymentOrders', N'MemberPromotionRole', 32),
        (N'dbo', N'PaymentOrders', N'MemberPromotionRoleLabel', 60),
        (N'dbo', N'PaymentOrders', N'CityName', 60),
        (N'dbo', N'PaymentOrders', N'PromotionSettlementStatus', 32),
        (N'dbo', N'PaymentOrders', N'PaymentChannel', 32),
        (N'dbo', N'PaymentOrders', N'WechatOutTradeNo', 64),
        (N'dbo', N'PaymentOrders', N'WechatPrepayId', 128),
        (N'dbo', N'PaymentOrders', N'WechatTransactionId', 64),
        (N'dbo', N'PaymentOrders', N'WechatPayStatus', 32),
        (N'dbo', N'PaymentOrders', N'RefundReason', 300),
        (N'dbo', N'PaymentOrders', N'Status', 32),
        (N'dbo', N'FulfillmentOrders', N'MemberLevelLabel', 60),
        (N'dbo', N'FulfillmentOrders', N'MemberPromotionRole', 32),
        (N'dbo', N'FulfillmentOrders', N'MemberPromotionRoleLabel', 60),
        (N'dbo', N'FulfillmentOrders', N'CityName', 60),
        (N'dbo', N'FulfillmentOrders', N'PromotionSettlementStatus', 32),
        (N'dbo', N'FulfillmentOrders', N'RefundReason', 300),
        (N'dbo', N'FulfillmentOrders', N'Status', 32),
        (N'dbo', N'FulfillmentOrders', N'Carrier', 60),
        (N'dbo', N'FulfillmentOrders', N'TrackingNo', 60),
        (N'dbo', N'FulfillmentOrders', N'PaymentChannel', 32),
        (N'dbo', N'FulfillmentOrders', N'WechatOutTradeNo', 64),
        (N'dbo', N'FulfillmentOrders', N'WechatPrepayId', 128),
        (N'dbo', N'FulfillmentOrders', N'WechatTransactionId', 64),
        (N'dbo', N'FulfillmentOrders', N'WechatPayStatus', 32),
        (N'dbo', N'MediaAssets', N'Type', 32),
        (N'dbo', N'MediaAssets', N'StorageUrl', 500),
        (N'dbo', N'TherapyDiaryPosts', N'ContentText', 1000),
        (N'dbo', N'TherapyDiaryPosts', N'Visibility', 32),
        (N'dbo', N'TherapyDiaryPosts', N'Status', 32),
        (N'dbo', N'TherapyDiaryAttachments', N'Type', 32),
        (N'dbo', N'TherapyDiaryAttachments', N'StorageUrl', 500),
        (N'dbo', N'TherapyDiaryComments', N'AuthorRole', 32),
        (N'dbo', N'TherapyDiaryComments', N'ContentText', 1000),
        (N'dbo', N'TherapyDiaryComments', N'Status', 32),
        (N'dbo', N'SignalMessages', N'FromRole', 32),
        (N'dbo', N'SignalMessages', N'ToRole', 32),
        (N'dbo', N'SignalMessages', N'Type', 32),
        (N'dbo', N'ActionLogs', N'Action', 60),
        (N'dbo', N'ActionLogs', N'PayloadJson', 2000);

    DECLARE @AmountColumns TABLE (
        SchemaName SYSNAME NOT NULL,
        TableName SYSNAME NOT NULL,
        ColumnName SYSNAME NOT NULL,
        PrecisionValue INT NOT NULL,
        ScaleValue INT NOT NULL,
        MaxAbsValue DECIMAL(18, 2) NOT NULL
    );

    INSERT INTO @AmountColumns (SchemaName, TableName, ColumnName, PrecisionValue, ScaleValue, MaxAbsValue)
    VALUES
        (N'dbo', N'MemberCategoryDiscounts', N'DiscountRate', 5, 2, 999.99),
        (N'dbo', N'PromotionSettings', N'PromoterCommissionRate', 5, 2, 999.99),
        (N'dbo', N'PromotionSettings', N'CityAgentCommissionRate', 5, 2, 999.99),
        (N'dbo', N'CommissionSettlements', N'TotalAmount', 12, 2, 9999999999.99),
        (N'dbo', N'WalletAccounts', N'AvailableBalance', 12, 2, 9999999999.99),
        (N'dbo', N'WalletAccounts', N'TotalInAmount', 12, 2, 9999999999.99),
        (N'dbo', N'WalletAccounts', N'TotalOutAmount', 12, 2, 9999999999.99),
        (N'dbo', N'WalletTransactions', N'Amount', 12, 2, 9999999999.99),
        (N'dbo', N'WalletTransactions', N'BalanceAfter', 12, 2, 9999999999.99),
        (N'dbo', N'WalletTransferRecords', N'Amount', 12, 2, 9999999999.99),
        (N'dbo', N'CommissionRecords', N'Amount', 12, 2, 9999999999.99),
        (N'dbo', N'Products', N'Price', 12, 2, 9999999999.99),
        (N'dbo', N'TherapyPlans', N'DailyPrice', 12, 2, 9999999999.99),
        (N'dbo', N'TherapyPlans', N'TotalPrice', 12, 2, 9999999999.99),
        (N'dbo', N'PlanItems', N'OriginalUnitPrice', 12, 2, 9999999999.99),
        (N'dbo', N'PlanItems', N'UnitPrice', 12, 2, 9999999999.99),
        (N'dbo', N'PlanItems', N'DiscountRate', 5, 2, 999.99),
        (N'dbo', N'PlanItems', N'DiscountAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PlanItems', N'Subtotal', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'PayableAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'Amount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'AdjustmentAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'OriginalAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'DiscountAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'LevelOneCommissionAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'LevelTwoCommissionAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'WalletUsedAmount', 12, 2, 9999999999.99),
        (N'dbo', N'PaymentOrders', N'ExternalPayAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'PayableAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'ActualAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'AdjustmentAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'OriginalAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'DiscountAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'LevelOneCommissionAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'LevelTwoCommissionAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'WalletUsedAmount', 12, 2, 9999999999.99),
        (N'dbo', N'FulfillmentOrders', N'ExternalPayAmount', 12, 2, 9999999999.99);

    DECLARE @ColumnStats TABLE (
        TableName NVARCHAR(260) NOT NULL,
        ColumnName SYSNAME NOT NULL,
        ActualValue DECIMAL(18, 2) NOT NULL,
        TargetValue DECIMAL(18, 2) NOT NULL,
        CheckType NVARCHAR(20) NOT NULL
    );

    DECLARE @Violations TABLE (
        TableName NVARCHAR(260) NOT NULL,
        ColumnName SYSNAME NOT NULL,
        ActualValue DECIMAL(18, 2) NOT NULL,
        TargetValue DECIMAL(18, 2) NOT NULL,
        Reason NVARCHAR(200) NOT NULL
    );

    DECLARE
        @SchemaName SYSNAME,
        @TableName SYSNAME,
        @ColumnName SYSNAME,
        @ObjectName NVARCHAR(260),
        @QualifiedTable NVARCHAR(260),
        @MaxLength INT,
        @ActualLength INT,
        @Sql NVARCHAR(MAX);

    DECLARE string_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName, TableName, ColumnName, MaxLength FROM @StringColumns;

    OPEN string_cursor;
    FETCH NEXT FROM string_cursor INTO @SchemaName, @TableName, @ColumnName, @MaxLength;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @ObjectName = @SchemaName + N'.' + @TableName;
        SET @QualifiedTable = QUOTENAME(@SchemaName) + N'.' + QUOTENAME(@TableName);
        IF OBJECT_ID(@ObjectName, 'U') IS NOT NULL AND COL_LENGTH(@ObjectName, @ColumnName) IS NOT NULL
        BEGIN
            SET @Sql = N'SELECT @ActualLength = ISNULL(MAX(LEN(' + QUOTENAME(@ColumnName) + N')), 0) FROM ' + @QualifiedTable + N';';
            EXEC sp_executesql @Sql, N'@ActualLength INT OUTPUT', @ActualLength OUTPUT;

            INSERT INTO @ColumnStats (TableName, ColumnName, ActualValue, TargetValue, CheckType)
            VALUES (@QualifiedTable, @ColumnName, @ActualLength, @MaxLength, N'length');

            IF @ActualLength > @MaxLength
            BEGIN
                INSERT INTO @Violations (TableName, ColumnName, ActualValue, TargetValue, Reason)
                VALUES (@QualifiedTable, @ColumnName, @ActualLength, @MaxLength, N'现有字符串长度超过目标字段长度');
            END
        END
        FETCH NEXT FROM string_cursor INTO @SchemaName, @TableName, @ColumnName, @MaxLength;
    END
    CLOSE string_cursor;
    DEALLOCATE string_cursor;

    DECLARE
        @PrecisionValue INT,
        @ScaleValue INT,
        @MaxAbsValue DECIMAL(18, 2),
        @ActualAmount DECIMAL(18, 2);

    DECLARE amount_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName, TableName, ColumnName, PrecisionValue, ScaleValue, MaxAbsValue FROM @AmountColumns;

    OPEN amount_cursor;
    FETCH NEXT FROM amount_cursor INTO @SchemaName, @TableName, @ColumnName, @PrecisionValue, @ScaleValue, @MaxAbsValue;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @ObjectName = @SchemaName + N'.' + @TableName;
        SET @QualifiedTable = QUOTENAME(@SchemaName) + N'.' + QUOTENAME(@TableName);
        IF OBJECT_ID(@ObjectName, 'U') IS NOT NULL AND COL_LENGTH(@ObjectName, @ColumnName) IS NOT NULL
        BEGIN
            SET @Sql = N'SELECT @ActualAmount = ISNULL(MAX(ABS(CONVERT(DECIMAL(18, 2), ' + QUOTENAME(@ColumnName) + N'))), 0) FROM ' + @QualifiedTable + N';';
            EXEC sp_executesql @Sql, N'@ActualAmount DECIMAL(18, 2) OUTPUT', @ActualAmount OUTPUT;

            INSERT INTO @ColumnStats (TableName, ColumnName, ActualValue, TargetValue, CheckType)
            VALUES (@QualifiedTable, @ColumnName, @ActualAmount, @MaxAbsValue, N'amount');

            IF @ActualAmount > @MaxAbsValue
            BEGIN
                INSERT INTO @Violations (TableName, ColumnName, ActualValue, TargetValue, Reason)
                VALUES (@QualifiedTable, @ColumnName, @ActualAmount, @MaxAbsValue, N'现有金额或比例超过目标 DECIMAL 精度');
            END
        END
        FETCH NEXT FROM amount_cursor INTO @SchemaName, @TableName, @ColumnName, @PrecisionValue, @ScaleValue, @MaxAbsValue;
    END
    CLOSE amount_cursor;
    DEALLOCATE amount_cursor;

    SELECT * FROM @ColumnStats ORDER BY TableName, ColumnName;

    IF EXISTS (SELECT 1 FROM @Violations)
    BEGIN
        SELECT * FROM @Violations ORDER BY TableName, ColumnName;
        THROW 51001, N'字段长度优化迁移停止：存在超出目标长度或精度的数据，请先清理后再执行。', 1;
    END

    DECLARE @DefaultConstraints TABLE (
        SchemaName SYSNAME NOT NULL,
        TableName SYSNAME NOT NULL,
        ColumnName SYSNAME NOT NULL,
        ConstraintName SYSNAME NOT NULL,
        Definition NVARCHAR(MAX) NOT NULL
    );

    INSERT INTO @DefaultConstraints (SchemaName, TableName, ColumnName, ConstraintName, Definition)
    SELECT
        OBJECT_SCHEMA_NAME(dc.parent_object_id),
        OBJECT_NAME(dc.parent_object_id),
        c.name,
        dc.name,
        dc.definition
    FROM sys.default_constraints dc
    INNER JOIN sys.columns c
        ON c.object_id = dc.parent_object_id
       AND c.column_id = dc.parent_column_id
    WHERE EXISTS (
        SELECT 1
        FROM @StringColumns sc
        WHERE sc.SchemaName = OBJECT_SCHEMA_NAME(dc.parent_object_id)
          AND sc.TableName = OBJECT_NAME(dc.parent_object_id)
          AND sc.ColumnName = c.name
    )
    OR EXISTS (
        SELECT 1
        FROM @AmountColumns ac
        WHERE ac.SchemaName = OBJECT_SCHEMA_NAME(dc.parent_object_id)
          AND ac.TableName = OBJECT_NAME(dc.parent_object_id)
          AND ac.ColumnName = c.name
    );

    DECLARE default_drop_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName, TableName, ConstraintName FROM @DefaultConstraints;

    OPEN default_drop_cursor;
    FETCH NEXT FROM default_drop_cursor INTO @SchemaName, @TableName, @ColumnName;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @Sql = N'ALTER TABLE ' + QUOTENAME(@SchemaName) + N'.' + QUOTENAME(@TableName) + N' DROP CONSTRAINT ' + QUOTENAME(@ColumnName) + N';';
        EXEC sp_executesql @Sql;
        FETCH NEXT FROM default_drop_cursor INTO @SchemaName, @TableName, @ColumnName;
    END
    CLOSE default_drop_cursor;
    DEALLOCATE default_drop_cursor;

    IF OBJECT_ID(N'dbo.Members', 'U') IS NOT NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Members') AND name = N'IX_Members_Phone')
            DROP INDEX IX_Members_Phone ON dbo.Members;
        IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Members') AND name = N'IX_Members_WechatOpenId')
            DROP INDEX IX_Members_WechatOpenId ON dbo.Members;
    END
    IF OBJECT_ID(N'dbo.PromotionApplications', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PromotionApplications') AND name = N'IX_PromotionApplications_Status')
        DROP INDEX IX_PromotionApplications_Status ON dbo.PromotionApplications;
    IF OBJECT_ID(N'dbo.WalletTransactions', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.WalletTransactions') AND name = N'IX_WalletTransactions_Type')
        DROP INDEX IX_WalletTransactions_Type ON dbo.WalletTransactions;
    IF OBJECT_ID(N'dbo.CommissionRecords', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CommissionRecords') AND name = N'IX_CommissionRecords_Status')
        DROP INDEX IX_CommissionRecords_Status ON dbo.CommissionRecords;
    IF OBJECT_ID(N'dbo.PointRecords', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PointRecords') AND name = N'IX_PointRecords_Status')
        DROP INDEX IX_PointRecords_Status ON dbo.PointRecords;
    IF OBJECT_ID(N'dbo.ConsultationSessions', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ConsultationSessions') AND name = N'IX_ConsultationSessions_Status')
        DROP INDEX IX_ConsultationSessions_Status ON dbo.ConsultationSessions;
    IF OBJECT_ID(N'dbo.PaymentOrders', 'U') IS NOT NULL
    BEGIN
        IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PaymentOrders') AND name = N'IX_PaymentOrders_Status')
            DROP INDEX IX_PaymentOrders_Status ON dbo.PaymentOrders;
        IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PaymentOrders') AND name = N'IX_PaymentOrders_WechatOutTradeNo')
            DROP INDEX IX_PaymentOrders_WechatOutTradeNo ON dbo.PaymentOrders;
    END
    IF OBJECT_ID(N'dbo.FulfillmentOrders', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.FulfillmentOrders') AND name = N'IX_FulfillmentOrders_Status')
        DROP INDEX IX_FulfillmentOrders_Status ON dbo.FulfillmentOrders;
    IF OBJECT_ID(N'dbo.MediaAssets', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MediaAssets') AND name = N'IX_MediaAssets_Type')
        DROP INDEX IX_MediaAssets_Type ON dbo.MediaAssets;
    IF OBJECT_ID(N'dbo.TherapyDiaryPosts', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TherapyDiaryPosts') AND name = N'IX_TherapyDiaryPosts_Status')
        DROP INDEX IX_TherapyDiaryPosts_Status ON dbo.TherapyDiaryPosts;
    IF OBJECT_ID(N'dbo.TherapyDiaryComments', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TherapyDiaryComments') AND name = N'IX_TherapyDiaryComments_Author')
        DROP INDEX IX_TherapyDiaryComments_Author ON dbo.TherapyDiaryComments;
    IF OBJECT_ID(N'dbo.ActionLogs', 'U') IS NOT NULL AND EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ActionLogs') AND name = N'IX_ActionLogs_Action')
        DROP INDEX IX_ActionLogs_Action ON dbo.ActionLogs;

    DECLARE
        @IsNullable BIT,
        @NullSql NVARCHAR(20);

    DECLARE string_alter_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName, TableName, ColumnName, MaxLength FROM @StringColumns;

    OPEN string_alter_cursor;
    FETCH NEXT FROM string_alter_cursor INTO @SchemaName, @TableName, @ColumnName, @MaxLength;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @ObjectName = @SchemaName + N'.' + @TableName;
        SET @QualifiedTable = QUOTENAME(@SchemaName) + N'.' + QUOTENAME(@TableName);
        IF OBJECT_ID(@ObjectName, 'U') IS NOT NULL AND COL_LENGTH(@ObjectName, @ColumnName) IS NOT NULL
        BEGIN
            SELECT @IsNullable = c.is_nullable
            FROM sys.columns c
            WHERE c.object_id = OBJECT_ID(@ObjectName)
              AND c.name = @ColumnName;
            SET @NullSql = CASE WHEN @IsNullable = 1 THEN N' NULL' ELSE N' NOT NULL' END;
            SET @Sql = N'ALTER TABLE ' + @QualifiedTable + N' ALTER COLUMN ' + QUOTENAME(@ColumnName) + N' NVARCHAR(' + CONVERT(NVARCHAR(10), @MaxLength) + N')' + @NullSql + N';';
            EXEC sp_executesql @Sql;
        END
        FETCH NEXT FROM string_alter_cursor INTO @SchemaName, @TableName, @ColumnName, @MaxLength;
    END
    CLOSE string_alter_cursor;
    DEALLOCATE string_alter_cursor;

    DECLARE amount_alter_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName, TableName, ColumnName, PrecisionValue, ScaleValue, MaxAbsValue FROM @AmountColumns;

    OPEN amount_alter_cursor;
    FETCH NEXT FROM amount_alter_cursor INTO @SchemaName, @TableName, @ColumnName, @PrecisionValue, @ScaleValue, @MaxAbsValue;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @ObjectName = @SchemaName + N'.' + @TableName;
        SET @QualifiedTable = QUOTENAME(@SchemaName) + N'.' + QUOTENAME(@TableName);
        IF OBJECT_ID(@ObjectName, 'U') IS NOT NULL AND COL_LENGTH(@ObjectName, @ColumnName) IS NOT NULL
        BEGIN
            SELECT @IsNullable = c.is_nullable
            FROM sys.columns c
            WHERE c.object_id = OBJECT_ID(@ObjectName)
              AND c.name = @ColumnName;
            SET @NullSql = CASE WHEN @IsNullable = 1 THEN N' NULL' ELSE N' NOT NULL' END;
            SET @Sql = N'ALTER TABLE ' + @QualifiedTable + N' ALTER COLUMN ' + QUOTENAME(@ColumnName) + N' DECIMAL(' + CONVERT(NVARCHAR(10), @PrecisionValue) + N', ' + CONVERT(NVARCHAR(10), @ScaleValue) + N')' + @NullSql + N';';
            EXEC sp_executesql @Sql;
        END
        FETCH NEXT FROM amount_alter_cursor INTO @SchemaName, @TableName, @ColumnName, @PrecisionValue, @ScaleValue, @MaxAbsValue;
    END
    CLOSE amount_alter_cursor;
    DEALLOCATE amount_alter_cursor;

    DECLARE
        @ConstraintName SYSNAME,
        @Definition NVARCHAR(MAX);

    DECLARE default_add_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName, TableName, ColumnName, ConstraintName, Definition FROM @DefaultConstraints;

    OPEN default_add_cursor;
    FETCH NEXT FROM default_add_cursor INTO @SchemaName, @TableName, @ColumnName, @ConstraintName, @Definition;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @Sql = N'ALTER TABLE ' + QUOTENAME(@SchemaName) + N'.' + QUOTENAME(@TableName)
            + N' ADD CONSTRAINT ' + QUOTENAME(@ConstraintName)
            + N' DEFAULT ' + @Definition
            + N' FOR ' + QUOTENAME(@ColumnName) + N';';
        EXEC sp_executesql @Sql;
        FETCH NEXT FROM default_add_cursor INTO @SchemaName, @TableName, @ColumnName, @ConstraintName, @Definition;
    END
    CLOSE default_add_cursor;
    DEALLOCATE default_add_cursor;

    IF OBJECT_ID(N'dbo.Members', 'U') IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Members') AND name = N'IX_Members_Phone')
            CREATE UNIQUE INDEX IX_Members_Phone ON dbo.Members(Phone);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.Members') AND name = N'IX_Members_WechatOpenId')
            CREATE INDEX IX_Members_WechatOpenId ON dbo.Members(WechatOpenId) WHERE WechatOpenId <> '';
    END
    IF OBJECT_ID(N'dbo.PromotionApplications', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PromotionApplications') AND name = N'IX_PromotionApplications_Status')
        CREATE INDEX IX_PromotionApplications_Status ON dbo.PromotionApplications([Status]);
    IF OBJECT_ID(N'dbo.WalletTransactions', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.WalletTransactions') AND name = N'IX_WalletTransactions_Type')
        CREATE INDEX IX_WalletTransactions_Type ON dbo.WalletTransactions([Type]);
    IF OBJECT_ID(N'dbo.CommissionRecords', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.CommissionRecords') AND name = N'IX_CommissionRecords_Status')
        CREATE INDEX IX_CommissionRecords_Status ON dbo.CommissionRecords([Status]);
    IF OBJECT_ID(N'dbo.PointRecords', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PointRecords') AND name = N'IX_PointRecords_Status')
        CREATE INDEX IX_PointRecords_Status ON dbo.PointRecords([Status]);
    IF OBJECT_ID(N'dbo.ConsultationSessions', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ConsultationSessions') AND name = N'IX_ConsultationSessions_Status')
        CREATE INDEX IX_ConsultationSessions_Status ON dbo.ConsultationSessions([Status]);
    IF OBJECT_ID(N'dbo.PaymentOrders', 'U') IS NOT NULL
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PaymentOrders') AND name = N'IX_PaymentOrders_Status')
            CREATE INDEX IX_PaymentOrders_Status ON dbo.PaymentOrders([Status]);
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.PaymentOrders') AND name = N'IX_PaymentOrders_WechatOutTradeNo')
            CREATE INDEX IX_PaymentOrders_WechatOutTradeNo ON dbo.PaymentOrders(WechatOutTradeNo) WHERE WechatOutTradeNo <> '';
    END
    IF OBJECT_ID(N'dbo.FulfillmentOrders', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.FulfillmentOrders') AND name = N'IX_FulfillmentOrders_Status')
        CREATE INDEX IX_FulfillmentOrders_Status ON dbo.FulfillmentOrders([Status]);
    IF OBJECT_ID(N'dbo.MediaAssets', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.MediaAssets') AND name = N'IX_MediaAssets_Type')
        CREATE INDEX IX_MediaAssets_Type ON dbo.MediaAssets([Type]);
    IF OBJECT_ID(N'dbo.TherapyDiaryPosts', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TherapyDiaryPosts') AND name = N'IX_TherapyDiaryPosts_Status')
        CREATE INDEX IX_TherapyDiaryPosts_Status ON dbo.TherapyDiaryPosts([Status]);
    IF OBJECT_ID(N'dbo.TherapyDiaryComments', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.TherapyDiaryComments') AND name = N'IX_TherapyDiaryComments_Author')
        CREATE INDEX IX_TherapyDiaryComments_Author ON dbo.TherapyDiaryComments(AuthorRole, AuthorId);
    IF OBJECT_ID(N'dbo.ActionLogs', 'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'dbo.ActionLogs') AND name = N'IX_ActionLogs_Action')
        CREATE INDEX IX_ActionLogs_Action ON dbo.ActionLogs([Action]);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
    BEGIN
        ROLLBACK TRANSACTION;
    END

    THROW;
END CATCH;
