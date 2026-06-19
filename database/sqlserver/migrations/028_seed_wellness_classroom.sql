SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.WellnessClassroomContents', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContents WHERE Id = N'class-content-sleep-001')
BEGIN
    INSERT INTO dbo.WellnessClassroomContents
        (Id, TenantId, Title, Subtitle, ContentType, CoverUrl, VideoUrl, VideoDurationSeconds, RichContent, PreviewContent, TagsJson,
         IsFree, Price, MemberFree, IsRecommended, IsHot, IsTop, SortOrder, Status, ViewCount, PlayCount, FavoriteCount, CommentCount,
         PublishedAt, CreatedAt, UpdatedAt, IsDeleted)
    VALUES
        (N'class-content-sleep-001', N'default', N'为什么你总是睡不好？', N'3分钟看懂睡眠质量背后的食养原因', N'video',
         N'/assets/classroom/sleep-tea.svg', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 332,
         N'<p>睡眠调理先看节律，再看饮食。睡前两小时减少高糖、高油和过量饮水，晚间以温润、轻负担的茶饮替代浓茶咖啡。</p><p>本节重点：入睡困难、夜醒、多梦和醒后疲惫的常见食养方向。</p>',
         N'先从晚餐时间、睡前饮品和情绪放松三个点做自查，找到最容易调整的一处开始。',
         N'["睡前轻养","睡眠改善","亚健康"]', 1, 0, 0, 1, 1, 1, 1, N'published', 12600, 8600, 128, 3,
         DATEADD(day, -8, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-content-stomach-001', N'default', N'饭后困倦，可能是脾胃在抗议', N'从进食顺序和饭后节律看脾胃负担', N'mixed',
         N'/assets/classroom/stomach-food.svg', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 258,
         N'<p>饭后犯困不一定只是睡眠不足，也可能与进食过快、主食过量、冷饮和饭后久坐有关。</p><ul><li>先喝温汤或温水，避免冰冷刺激。</li><li>晚餐少油腻，七分饱即可。</li><li>饭后轻走十分钟，不立刻躺下。</li></ul>',
         N'试看：饭后困倦常见于脾胃运化压力偏大的人群，先观察晚餐结构和饭后活动。',
         N'["脾胃调理","饭后困倦","饮食节律"]', 0, 19.90, 1, 1, 1, 0, 2, N'published', 9860, 6320, 88, 2,
         DATEADD(day, -6, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-content-liver-001', N'default', N'情绪紧绷时，先学会疏肝轻养', N'肝气调理不是猛补，而是让节律顺起来', N'article',
         N'/assets/classroom/liver-mood.svg', N'', 0,
         N'<p>肝气调理重在疏达。日常可从固定睡眠时间、减少熬夜、晚间热敷和清淡食养开始。</p><p>适合长期压力大、胸胁不舒、睡前脑子停不下来的人群作为日常参考。</p>',
         N'试看：情绪和睡眠互相影响，调理时不要只盯着单个症状。',
         N'["肝气调理","情绪","睡眠"]', 1, 0, 0, 1, 0, 0, 3, N'published', 15200, 0, 64, 1,
         DATEADD(day, -4, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-content-women-001', N'default', N'女士气色差，先从补气养血开始', N'看懂气血不足的日常食养信号', N'video',
         N'/assets/classroom/women-blood.svg', N'https://interactive-examples.mdn.mozilla.net/media/cc0-videos/flower.mp4', 405,
         N'<p>气血调理要温和持续，常见切入点包括早餐质量、经期前后作息、过度节食和久坐少动。</p><p>本节会讲到适合日常搭配的红枣、桂圆、枸杞等食材边界。</p>',
         N'试看：气色、手脚温度、疲劳感和睡眠状态，可以一起作为观察指标。',
         N'["女士气血","补气养血","食养"]', 0, 29.90, 1, 1, 1, 0, 4, N'published', 11500, 7140, 96, 2,
         DATEADD(day, -3, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-content-lung-001', N'default', N'换季嗓子干，润肺不等于猛喝凉茶', N'秋冬润燥与日常饮水方法', N'article',
         N'/assets/classroom/lung-season.svg', N'', 0,
         N'<p>润肺养护要区分干燥、寒凉和上火感。日常更推荐少量多次温饮，搭配梨、百合、银耳等温和食材。</p><p>如果长期咳嗽或明显不适，应及时就医，食养只作为日常辅助。</p>',
         N'试看：换季干燥时，先减少辛辣煎炸和熬夜。',
         N'["润肺","换季养护","日常食养"]', 1, 0, 0, 0, 0, 0, 5, N'published', 8560, 0, 52, 0,
         DATEADD(day, -2, SYSUTCDATETIME()), SYSUTCDATETIME(), SYSUTCDATETIME(), 0);
END
GO

IF OBJECT_ID('dbo.WellnessClassroomContentCategories', 'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
    SELECT N'class-ccat-sleep-9', N'default', N'class-content-sleep-001', N'cat-primary-9', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-9') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-sleep-001' AND CategoryId = N'cat-primary-9');

    INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
    SELECT N'class-ccat-stomach-5', N'default', N'class-content-stomach-001', N'cat-primary-5', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-5') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-stomach-001' AND CategoryId = N'cat-primary-5');

    INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
    SELECT N'class-ccat-liver-1', N'default', N'class-content-liver-001', N'cat-primary-1', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-1') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-liver-001' AND CategoryId = N'cat-primary-1');

    INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
    SELECT N'class-ccat-women-14', N'default', N'class-content-women-001', N'cat-primary-14', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-14') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-women-001' AND CategoryId = N'cat-primary-14');

    INSERT INTO dbo.WellnessClassroomContentCategories (Id, TenantId, ContentId, CategoryId, CreatedAt)
    SELECT N'class-ccat-lung-4', N'default', N'class-content-lung-001', N'cat-primary-4', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-4') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomContentCategories WHERE ContentId = N'class-content-lung-001' AND CategoryId = N'cat-primary-4');
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopics', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopics WHERE Id = N'class-topic-seven-days-001')
BEGIN
    INSERT INTO dbo.WellnessClassroomTopics
        (Id, TenantId, Title, Subtitle, CoverUrl, Description, TagsJson, IsFree, Price, MemberFree, IsRecommended, IsHot, SortOrder, Status,
         LearnCount, PurchaseCount, CreatedAt, UpdatedAt, IsDeleted)
    VALUES
        (N'class-topic-seven-days-001', N'default', N'睡前轻养 · 7天调理专题', N'从作息、情绪到茶饮的连续学习', N'/assets/classroom/topic-seven-days.svg',
         N'适合长期入睡困难、夜醒、多梦、醒后疲惫的人群进行日常食养学习。专题按 7 天节律拆解，每天一个轻任务。',
         N'["睡眠专题","7天学习","亚健康"]', 0, 99.00, 1, 1, 1, 1, N'published', 23800, 168, SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-topic-spleen-001', N'default', N'脾胃不舒服怎么调？', N'饭后困倦、腹胀与饮食节律专题', N'/assets/classroom/stomach-food.svg',
         N'围绕脾胃运化、饮食节律和饭后习惯展开，帮助用户建立温和、可坚持的日常调理方式。',
         N'["脾胃专题","饮食节律"]', 1, 0, 0, 1, 0, 2, N'published', 31700, 0, SYSUTCDATETIME(), SYSUTCDATETIME(), 0),
        (N'class-topic-women-001', N'default', N'女性气血调理指南', N'从气色、疲劳和经期前后看食养', N'/assets/classroom/women-blood.svg',
         N'专题聚焦女性常见气血不足表现，强调温和食养、作息和运动配合。',
         N'["女性专题","气血"]', 0, 69.00, 1, 0, 1, 3, N'published', 28600, 92, SYSUTCDATETIME(), SYSUTCDATETIME(), 0);
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopicCategories', 'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.WellnessClassroomTopicCategories (Id, TenantId, TopicId, CategoryId, CreatedAt)
    SELECT N'class-tcat-seven-9', N'default', N'class-topic-seven-days-001', N'cat-primary-9', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-9') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories WHERE TopicId = N'class-topic-seven-days-001' AND CategoryId = N'cat-primary-9');
    INSERT INTO dbo.WellnessClassroomTopicCategories (Id, TenantId, TopicId, CategoryId, CreatedAt)
    SELECT N'class-tcat-spleen-5', N'default', N'class-topic-spleen-001', N'cat-primary-5', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-5') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories WHERE TopicId = N'class-topic-spleen-001' AND CategoryId = N'cat-primary-5');
    INSERT INTO dbo.WellnessClassroomTopicCategories (Id, TenantId, TopicId, CategoryId, CreatedAt)
    SELECT N'class-tcat-women-14', N'default', N'class-topic-women-001', N'cat-primary-14', SYSUTCDATETIME()
    WHERE EXISTS (SELECT 1 FROM dbo.SyndromeCategories WHERE Id = N'cat-primary-14') AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicCategories WHERE TopicId = N'class-topic-women-001' AND CategoryId = N'cat-primary-14');
END
GO

IF OBJECT_ID('dbo.WellnessClassroomTopicContents', 'U') IS NOT NULL
BEGIN
    INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
    SELECT N'class-catalog-seven-1', N'default', N'class-topic-seven-days-001', N'class-content-sleep-001', 1, 1, SYSUTCDATETIME()
    WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-seven-days-001' AND ContentId = N'class-content-sleep-001');
    INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
    SELECT N'class-catalog-seven-2', N'default', N'class-topic-seven-days-001', N'class-content-liver-001', 2, 0, SYSUTCDATETIME()
    WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-seven-days-001' AND ContentId = N'class-content-liver-001');
    INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
    SELECT N'class-catalog-spleen-1', N'default', N'class-topic-spleen-001', N'class-content-stomach-001', 1, 1, SYSUTCDATETIME()
    WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-spleen-001' AND ContentId = N'class-content-stomach-001');
    INSERT INTO dbo.WellnessClassroomTopicContents (Id, TenantId, TopicId, ContentId, SortOrder, IsTrial, CreatedAt)
    SELECT N'class-catalog-women-1', N'default', N'class-topic-women-001', N'class-content-women-001', 1, 1, SYSUTCDATETIME()
    WHERE NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomTopicContents WHERE TopicId = N'class-topic-women-001' AND ContentId = N'class-content-women-001');
END
GO

IF OBJECT_ID('dbo.WellnessClassroomComments', 'U') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM dbo.WellnessClassroomComments WHERE Id = N'class-comment-sleep-001')
BEGIN
    INSERT INTO dbo.WellnessClassroomComments
        (Id, TenantId, ContentId, MemberId, MemberNickname, MemberAvatarUrl, Content, LikeCount, IsVisible, CreatedAt, UpdatedAt, IsDeleted)
    VALUES
        (N'class-comment-sleep-001', N'default', N'class-content-sleep-001', N'member-demo-1', N'小满', N'', N'看完才知道，原来睡前饮品和晚餐时间影响这么明显。', 32, 1, DATEADD(day, -2, SYSUTCDATETIME()), SYSUTCDATETIME(), 0),
        (N'class-comment-sleep-002', N'default', N'class-content-sleep-001', N'member-demo-2', N'静心', N'', N'讲得很专业，也比较容易照着做。', 18, 1, DATEADD(day, -1, SYSUTCDATETIME()), SYSUTCDATETIME(), 0),
        (N'class-comment-stomach-001', N'default', N'class-content-stomach-001', N'member-demo-3', N'安然', N'', N'饭后散步这个建议很实用，准备坚持一周看看。', 15, 1, DATEADD(hour, -10, SYSUTCDATETIME()), SYSUTCDATETIME(), 0);
END
GO
