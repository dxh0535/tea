IF COL_LENGTH('dbo.SyndromeChildCategories', 'LogoImageUrl') IS NULL
BEGIN
    ALTER TABLE dbo.SyndromeChildCategories
    ADD LogoImageUrl NVARCHAR(500) NOT NULL CONSTRAINT DF_SyndromeChildCategories_LogoImageUrl DEFAULT N'';
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-nodule')
BEGIN
    INSERT INTO dbo.SyndromeCategories
        (Id, Name, SortOrder, Description, LogoImageUrl, HomeGroup, FunctionDescriptionEnabled, FunctionDescriptionHtml, Active)
    VALUES
        (N'cat-primary-nodule', N'结节', 17, N'甲状腺、肺、肝肾、乳腺等常见结节分类入口。', N'', N'nodule_polyp', 0, N'', 1);
END
GO

IF NOT EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-polyp')
BEGIN
    INSERT INTO dbo.SyndromeCategories
        (Id, Name, SortOrder, Description, LogoImageUrl, HomeGroup, FunctionDescriptionEnabled, FunctionDescriptionHtml, Active)
    VALUES
        (N'cat-primary-polyp', N'息肉', 18, N'肠胃、鼻腔、子宫宫颈、胆囊等常见息肉分类入口。', N'', N'nodule_polyp', 0, N'', 1);
END
GO

DECLARE @NoduleChildren TABLE
(
    Id NVARCHAR(50) NOT NULL,
    Name NVARCHAR(60) NOT NULL,
    Description NVARCHAR(200) NOT NULL,
    LogoSourceName NVARCHAR(60) NOT NULL,
    SortOrder INT NOT NULL
);

INSERT INTO @NoduleChildren (Id, Name, Description, LogoSourceName, SortOrder)
VALUES
    (N'cat-secondary-nodule-thyroid', N'甲状腺结节', N'甲状腺常见结节类型，含体检发现的单发或多发结节。', N'', 1),
    (N'cat-secondary-nodule-lung', N'肺结节', N'肺小结节、肺孤立结节等影像提示类型。', N'肺', 2),
    (N'cat-secondary-nodule-liver', N'肝结节', N'肝囊肿、肝血管瘤等常见肝部结节样表现。', N'肝', 3),
    (N'cat-secondary-nodule-kidney', N'肾结节', N'肾囊肿、实性结节等肾部结节样表现。', N'肾', 4),
    (N'cat-secondary-nodule-breast', N'乳腺结节', N'乳腺纤维腺瘤、囊性结节等常见类型。', N'女性问题', 5),
    (N'cat-secondary-nodule-spleen', N'脾结节', N'较少见，多见于良性囊肿等影像提示。', N'脾胃', 6),
    (N'cat-secondary-nodule-pancreas', N'胰腺结节', N'胰腺囊性病变等胰腺结节样表现。', N'脾胃', 7),
    (N'cat-secondary-nodule-parathyroid', N'甲状旁腺结节', N'偶见甲状旁腺结节，需要结合检查资料判断。', N'', 8),
    (N'cat-secondary-nodule-lymph', N'淋巴结结节', N'颈部、腋下、腹股沟等部位淋巴结结节。', N'', 9);

INSERT INTO dbo.SyndromeChildCategories
    (Id, CategoryId, Name, SortOrder, Description, LogoImageUrl, TongueImageUrl, TongueDescription, TongueImageIsUniqueDiagnosis, Active)
SELECT
    item.Id,
    N'cat-primary-nodule',
    item.Name,
    item.SortOrder,
    item.Description,
    COALESCE(NULLIF(source.LogoImageUrl, N''), N''),
    N'',
    N'',
    0,
    1
FROM @NoduleChildren item
LEFT JOIN dbo.SyndromeCategories source ON source.Name = item.LogoSourceName
WHERE NOT EXISTS (SELECT 1 FROM dbo.SyndromeChildCategories existing WHERE existing.Id = item.Id);
GO

DECLARE @PolypChildren TABLE
(
    Id NVARCHAR(50) NOT NULL,
    Name NVARCHAR(60) NOT NULL,
    Description NVARCHAR(200) NOT NULL,
    LogoSourceName NVARCHAR(60) NOT NULL,
    SortOrder INT NOT NULL
);

INSERT INTO @PolypChildren (Id, Name, Description, LogoSourceName, SortOrder)
VALUES
    (N'cat-secondary-polyp-colon', N'结肠息肉', N'右侧结肠、左侧结肠等肠道息肉类型。', N'小肠大肠', 1),
    (N'cat-secondary-polyp-rectum', N'直肠息肉', N'直肠部位息肉，常见于肠镜检查提示。', N'小肠大肠', 2),
    (N'cat-secondary-polyp-stomach', N'胃息肉', N'胃窦、胃体等胃部息肉类型。', N'脾胃', 3),
    (N'cat-secondary-polyp-nasal', N'鼻息肉', N'鼻腔、鼻窦息肉等耳鼻喉常见类型。', N'肺', 4),
    (N'cat-secondary-polyp-endometrium', N'子宫内膜息肉', N'子宫内膜息肉，适用于妇科检查提示。', N'女性问题', 5),
    (N'cat-secondary-polyp-cervix', N'宫颈息肉', N'宫颈息肉，适用于妇科检查提示。', N'女性问题', 6),
    (N'cat-secondary-polyp-bladder', N'膀胱息肉', N'膀胱息肉及相关泌尿系统息肉样表现。', N'膀胱三焦', 7),
    (N'cat-secondary-polyp-gallbladder', N'胆囊息肉', N'胆囊息肉及胆囊壁隆起样病变。', N'胆', 8),
    (N'cat-secondary-polyp-larynx', N'喉息肉', N'喉部、声带息肉等咽喉部位类型。', N'肺', 9),
    (N'cat-secondary-polyp-anal-canal', N'肛管息肉', N'直肠、肛管部位息肉类型。', N'小肠大肠', 10);

INSERT INTO dbo.SyndromeChildCategories
    (Id, CategoryId, Name, SortOrder, Description, LogoImageUrl, TongueImageUrl, TongueDescription, TongueImageIsUniqueDiagnosis, Active)
SELECT
    item.Id,
    N'cat-primary-polyp',
    item.Name,
    item.SortOrder,
    item.Description,
    COALESCE(NULLIF(source.LogoImageUrl, N''), N''),
    N'',
    N'',
    0,
    1
FROM @PolypChildren item
LEFT JOIN dbo.SyndromeCategories source ON source.Name = item.LogoSourceName
WHERE NOT EXISTS (SELECT 1 FROM dbo.SyndromeChildCategories existing WHERE existing.Id = item.Id);
GO
