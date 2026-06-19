IF OBJECT_ID('dbo.ConstitutionTypes', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.ConstitutionTypes (
        Id NVARCHAR(50) NOT NULL CONSTRAINT PK_ConstitutionTypes PRIMARY KEY,
        Code NVARCHAR(40) NOT NULL,
        Name NVARCHAR(30) NOT NULL,
        CoreFeatures NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_CoreFeatures DEFAULT N'',
        ExternalSigns NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_ExternalSigns DEFAULT N'',
        CommonProblems NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_CommonProblems DEFAULT N'',
        UserFriendlySummary NVARCHAR(300) NOT NULL CONSTRAINT DF_ConstitutionTypes_UserFriendlySummary DEFAULT N'',
        SortOrder INT NOT NULL CONSTRAINT DF_ConstitutionTypes_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_ConstitutionTypes_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConstitutionTypes_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_ConstitutionTypes_UpdatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ConstitutionTypes_Code' AND object_id = OBJECT_ID(N'dbo.ConstitutionTypes'))
BEGIN
    CREATE UNIQUE INDEX UX_ConstitutionTypes_Code ON dbo.ConstitutionTypes(Code);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ConstitutionTypes_Name' AND object_id = OBJECT_ID(N'dbo.ConstitutionTypes'))
BEGIN
    CREATE UNIQUE INDEX UX_ConstitutionTypes_Name ON dbo.ConstitutionTypes(Name);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConstitutionTypes_Active_SortOrder' AND object_id = OBJECT_ID(N'dbo.ConstitutionTypes'))
BEGIN
    CREATE INDEX IX_ConstitutionTypes_Active_SortOrder ON dbo.ConstitutionTypes(Active, SortOrder, Id);
END
GO

MERGE dbo.ConstitutionTypes AS target
USING (VALUES
    (N'constitution-balanced', N'balanced', N'平和体质', N'阴阳平衡，气血充足', N'精力好、面色红润、睡眠好', N'基本无明显问题', N'身体状态良好，属于健康体质', 1, 1),
    (N'constitution-qi-deficiency', N'qi_deficiency', N'气虚体质', N'气不足，能量偏低', N'容易疲劳、气短、动则出汗', N'免疫力低、易感冒、乏力', N'容易疲劳，属于亚健康体质', 2, 1),
    (N'constitution-yang-deficiency', N'yang_deficiency', N'阳虚体质', N'阳气不足，偏寒', N'手脚冰凉、怕冷、喜热饮', N'腹泻、精神差、宫寒', N'身体偏寒，属于怕冷体质', 3, 1),
    (N'constitution-yin-deficiency', N'yin_deficiency', N'阴虚体质', N'阴液不足，虚火上升', N'口干、手脚心热、失眠', N'上火、烦躁、睡眠差', N'容易燥热，属于虚火体质', 4, 1),
    (N'constitution-phlegm-dampness', N'phlegm_dampness', N'痰湿体质', N'湿气重，代谢差', N'偏胖、身体沉重、爱困', N'肥胖、油腻、痰多', N'湿气重，属于易胖体质', 5, 1),
    (N'constitution-damp-heat', N'damp_heat', N'湿热体质', N'湿+热并存', N'长痘、出油多、口苦', N'上火、口臭、炎症', N'容易上火，属于湿热体质', 6, 1),
    (N'constitution-blood-stasis', N'blood_stasis', N'血瘀体质', N'气血运行不畅', N'面色暗、有斑、唇暗', N'痛经、刺痛、结节风险', N'循环差，属于瘀堵体质', 7, 1),
    (N'constitution-qi-stagnation', N'qi_stagnation', N'气郁体质', N'气机不畅，情绪压抑', N'爱叹气、胸闷、压力大', N'失眠、焦虑、结节风险', N'压力大，属于情绪体质', 8, 1),
    (N'constitution-special-diathesis', N'special_diathesis', N'特禀体质', N'体质敏感，易过敏', N'鼻炎、皮肤敏感、过敏反复', N'过敏、免疫异常', N'容易过敏，属于敏感体质', 9, 1)
) AS source (Id, Code, Name, CoreFeatures, ExternalSigns, CommonProblems, UserFriendlySummary, SortOrder, Active)
ON target.Id = source.Id
WHEN MATCHED THEN
    UPDATE SET
        Code = source.Code,
        Name = source.Name,
        CoreFeatures = source.CoreFeatures,
        ExternalSigns = source.ExternalSigns,
        CommonProblems = source.CommonProblems,
        UserFriendlySummary = source.UserFriendlySummary,
        SortOrder = source.SortOrder,
        Active = source.Active,
        UpdatedAt = SYSUTCDATETIME()
WHEN NOT MATCHED THEN
    INSERT (Id, Code, Name, CoreFeatures, ExternalSigns, CommonProblems, UserFriendlySummary, SortOrder, Active, CreatedAt, UpdatedAt)
    VALUES (source.Id, source.Code, source.Name, source.CoreFeatures, source.ExternalSigns, source.CommonProblems, source.UserFriendlySummary, source.SortOrder, source.Active, SYSUTCDATETIME(), SYSUTCDATETIME());
GO
