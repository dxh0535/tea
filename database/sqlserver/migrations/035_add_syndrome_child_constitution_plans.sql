IF OBJECT_ID('dbo.SyndromeChildConstitutionPlans', 'U') IS NULL
BEGIN
    CREATE TABLE dbo.SyndromeChildConstitutionPlans (
        Id NVARCHAR(80) NOT NULL CONSTRAINT PK_SyndromeChildConstitutionPlans PRIMARY KEY,
        SecondaryCategoryId NVARCHAR(50) NOT NULL,
        ConstitutionTypeId NVARCHAR(50) NOT NULL,
        ConstitutionPatternName NVARCHAR(30) NOT NULL,
        MainFeatures NVARCHAR(300) NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_MainFeatures DEFAULT N'',
        TeaTherapyPrinciple NVARCHAR(300) NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_TeaTherapyPrinciple DEFAULT N'',
        TeaTreatmentSolutionId NVARCHAR(50) NULL,
        SortOrder INT NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_SortOrder DEFAULT 1,
        Active BIT NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_Active DEFAULT 1,
        CreatedAt DATETIME2 NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_CreatedAt DEFAULT SYSUTCDATETIME(),
        UpdatedAt DATETIME2 NOT NULL CONSTRAINT DF_SyndromeChildConstitutionPlans_UpdatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT FK_SyndromeChildConstitutionPlans_SecondaryCategory FOREIGN KEY (SecondaryCategoryId) REFERENCES dbo.SyndromeChildCategories(Id),
        CONSTRAINT FK_SyndromeChildConstitutionPlans_ConstitutionType FOREIGN KEY (ConstitutionTypeId) REFERENCES dbo.ConstitutionTypes(Id),
        CONSTRAINT FK_SyndromeChildConstitutionPlans_TeaTreatmentSolution FOREIGN KEY (TeaTreatmentSolutionId) REFERENCES dbo.TeaTreatmentSolutions(Id)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_SyndromeChildConstitutionPlans_Secondary_Pattern' AND object_id = OBJECT_ID(N'dbo.SyndromeChildConstitutionPlans'))
BEGIN
    CREATE UNIQUE INDEX UX_SyndromeChildConstitutionPlans_Secondary_Pattern
        ON dbo.SyndromeChildConstitutionPlans(SecondaryCategoryId, ConstitutionPatternName);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SyndromeChildConstitutionPlans_Secondary_Active_SortOrder' AND object_id = OBJECT_ID(N'dbo.SyndromeChildConstitutionPlans'))
BEGIN
    CREATE INDEX IX_SyndromeChildConstitutionPlans_Secondary_Active_SortOrder
        ON dbo.SyndromeChildConstitutionPlans(SecondaryCategoryId, Active, SortOrder, Id);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SyndromeChildConstitutionPlans_Constitution_Active_SortOrder' AND object_id = OBJECT_ID(N'dbo.SyndromeChildConstitutionPlans'))
BEGIN
    CREATE INDEX IX_SyndromeChildConstitutionPlans_Constitution_Active_SortOrder
        ON dbo.SyndromeChildConstitutionPlans(ConstitutionTypeId, Active, SortOrder, Id);
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_SyndromeChildConstitutionPlans_TeaTreatmentSolution' AND object_id = OBJECT_ID(N'dbo.SyndromeChildConstitutionPlans'))
BEGIN
    CREATE INDEX IX_SyndromeChildConstitutionPlans_TeaTreatmentSolution
        ON dbo.SyndromeChildConstitutionPlans(TeaTreatmentSolutionId);
END
GO

MERGE dbo.SyndromeChildConstitutionPlans AS target
USING (
    SELECT
        source.Id,
        source.SecondaryCategoryId,
        constitution.Id AS ConstitutionTypeId,
        source.ConstitutionPatternName,
        source.MainFeatures,
        source.TeaTherapyPrinciple,
        CAST(NULL AS NVARCHAR(50)) AS TeaTreatmentSolutionId,
        source.SortOrder,
        CAST(1 AS BIT) AS Active
    FROM (VALUES
        (N'sccp-nodule-thyroid-qi-stagnation', N'cat-secondary-nodule-thyroid', N'qi_stagnation', N'气滞型', N'情绪抑郁或易怒、胸闷、咽喉异物感', N'疏肝理气、化痰散结', 1),
        (N'sccp-nodule-thyroid-yin-deficiency', N'cat-secondary-nodule-thyroid', N'yin_deficiency', N'阴虚火旺型', N'体质偏瘦、口干、易上火、心烦、睡眠差', N'滋阴清火、软坚散结', 2),
        (N'sccp-nodule-thyroid-phlegm-dampness', N'cat-secondary-nodule-thyroid', N'phlegm_dampness', N'痰湿型', N'体型偏胖、舌苔厚腻、痰多、消化差', N'健脾化痰、利湿消结', 3),
        (N'sccp-nodule-lung-phlegm-dampness', N'cat-secondary-nodule-lung', N'phlegm_dampness', N'痰湿型', N'体型偏胖、舌苔厚腻、痰多、体倦', N'健脾化痰、利湿消结', 1),
        (N'sccp-nodule-lung-spleen-dampness', N'cat-secondary-nodule-lung', N'phlegm_dampness', N'脾虚湿困型', N'容易疲倦、消化差、水湿停滞、痰湿内生', N'健脾化湿、软坚消结', 2),
        (N'sccp-nodule-liver-qi-stagnation', N'cat-secondary-nodule-liver', N'qi_stagnation', N'气滞型', N'情绪抑郁或易怒、胸闷、胁肋不舒', N'疏肝理气、化痰散结', 1),
        (N'sccp-nodule-liver-blood-stasis', N'cat-secondary-nodule-liver', N'blood_stasis', N'血瘀型', N'结节坚硬、局部压痛、面色暗淡', N'活血化瘀、软坚散结', 2),
        (N'sccp-nodule-liver-yin-deficiency', N'cat-secondary-nodule-liver', N'yin_deficiency', N'阴虚火旺型', N'体质偏瘦、口干、易上火、睡眠差', N'滋阴清火、软坚散结', 3),
        (N'sccp-nodule-kidney-yin-deficiency', N'cat-secondary-nodule-kidney', N'yin_deficiency', N'阴虚火旺型', N'体质偏瘦、口干、心烦、睡眠差', N'滋阴清火、软坚散结', 1),
        (N'sccp-nodule-kidney-spleen-dampness', N'cat-secondary-nodule-kidney', N'phlegm_dampness', N'脾虚湿困型', N'容易疲倦、消化差、水湿停滞、浮肿感', N'健脾化湿、软坚散结', 2),
        (N'sccp-nodule-breast-qi-stagnation', N'cat-secondary-nodule-breast', N'qi_stagnation', N'气滞型', N'情绪压抑、胸部胀痛、乳房胀痛', N'疏肝理气、软坚化痰', 1),
        (N'sccp-nodule-spleen-spleen-dampness', N'cat-secondary-nodule-spleen', N'phlegm_dampness', N'脾虚湿困型', N'容易疲倦、消化差、水湿停滞', N'健脾化湿、软坚散结', 1),
        (N'sccp-nodule-pancreas-phlegm-dampness', N'cat-secondary-nodule-pancreas', N'phlegm_dampness', N'痰湿型', N'体型偏胖、舌苔厚腻、痰湿内生', N'健脾化痰、软坚消结', 1),
        (N'sccp-nodule-parathyroid-qi-stagnation', N'cat-secondary-nodule-parathyroid', N'qi_stagnation', N'气滞型', N'情绪抑郁、易怒、局部压迫感', N'疏肝理气、活血软坚', 1),
        (N'sccp-nodule-lymph-blood-stasis', N'cat-secondary-nodule-lymph', N'blood_stasis', N'血瘀型', N'结节坚硬、局部肿胀、触痛', N'活血化瘀、软坚消肿', 1),
        (N'sccp-polyp-colon-spleen-dampness', N'cat-secondary-polyp-colon', N'phlegm_dampness', N'脾虚湿困型', N'容易疲倦、消化差、水湿停滞、痰湿内生', N'健脾化湿、软坚消积', 1),
        (N'sccp-polyp-colon-blood-stasis', N'cat-secondary-polyp-colon', N'blood_stasis', N'血瘀型', N'结节坚硬、触痛、局部循环差', N'活血化瘀、软坚消积', 2),
        (N'sccp-polyp-rectum-spleen-dampness', N'cat-secondary-polyp-rectum', N'phlegm_dampness', N'脾虚湿困型', N'消化差、腹胀、痰湿停滞', N'健脾化湿、软坚消积', 1),
        (N'sccp-polyp-stomach-spleen-dampness', N'cat-secondary-polyp-stomach', N'phlegm_dampness', N'脾虚湿困型', N'消化差、腹胀、体倦', N'健脾养胃、软坚消积', 1),
        (N'sccp-polyp-stomach-yin-deficiency', N'cat-secondary-polyp-stomach', N'yin_deficiency', N'阴虚火旺型', N'体质偏瘦、口干、心烦、易上火', N'滋阴清火、软坚散结', 2),
        (N'sccp-polyp-nasal-phlegm-dampness', N'cat-secondary-polyp-nasal', N'phlegm_dampness', N'痰湿型', N'鼻腔湿重、流涕、鼻阻塞', N'化痰利湿、软坚散结', 1),
        (N'sccp-polyp-endometrium-blood-stasis', N'cat-secondary-polyp-endometrium', N'blood_stasis', N'血瘀型', N'月经不调、腰腹酸痛、局部瘀阻', N'活血化瘀、软坚消积', 1),
        (N'sccp-polyp-cervix-blood-stasis', N'cat-secondary-polyp-cervix', N'blood_stasis', N'血瘀型', N'白带异常、局部压痛', N'活血化瘀、软坚消积', 1),
        (N'sccp-polyp-bladder-qi-stagnation', N'cat-secondary-polyp-bladder', N'qi_stagnation', N'气滞型', N'小便不畅、局部不适', N'疏肝理气、活血软坚', 1),
        (N'sccp-polyp-gallbladder-spleen-dampness', N'cat-secondary-polyp-gallbladder', N'phlegm_dampness', N'脾虚湿困型', N'消化差、易胀、体倦', N'健脾化湿、软坚消积', 1),
        (N'sccp-polyp-larynx-qi-stagnation', N'cat-secondary-polyp-larynx', N'qi_stagnation', N'气滞型', N'声音嘶哑、咽喉不适', N'疏肝理气、软坚消结', 1),
        (N'sccp-polyp-anal-canal-spleen-dampness', N'cat-secondary-polyp-anal-canal', N'phlegm_dampness', N'脾虚湿困型', N'消化差、便秘或腹胀', N'健脾化湿、软坚消积', 1)
    ) AS source (Id, SecondaryCategoryId, ConstitutionCode, ConstitutionPatternName, MainFeatures, TeaTherapyPrinciple, SortOrder)
    INNER JOIN dbo.SyndromeChildCategories secondary ON secondary.Id = source.SecondaryCategoryId
    INNER JOIN dbo.ConstitutionTypes constitution ON constitution.Code = source.ConstitutionCode
) AS source
ON target.SecondaryCategoryId = source.SecondaryCategoryId
   AND target.ConstitutionPatternName = source.ConstitutionPatternName
WHEN MATCHED THEN
    UPDATE SET
        Id = source.Id,
        ConstitutionTypeId = source.ConstitutionTypeId,
        MainFeatures = source.MainFeatures,
        TeaTherapyPrinciple = source.TeaTherapyPrinciple,
        SortOrder = source.SortOrder,
        Active = source.Active,
        UpdatedAt = SYSUTCDATETIME()
WHEN NOT MATCHED THEN
    INSERT (Id, SecondaryCategoryId, ConstitutionTypeId, ConstitutionPatternName, MainFeatures, TeaTherapyPrinciple, TeaTreatmentSolutionId, SortOrder, Active, CreatedAt, UpdatedAt)
    VALUES (source.Id, source.SecondaryCategoryId, source.ConstitutionTypeId, source.ConstitutionPatternName, source.MainFeatures, source.TeaTherapyPrinciple, source.TeaTreatmentSolutionId, source.SortOrder, source.Active, SYSUTCDATETIME(), SYSUTCDATETIME());
GO
