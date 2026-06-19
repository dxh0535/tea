SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.SyndromeCategories', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.SyndromeCategories', 'LogoImageUrl') IS NOT NULL
BEGIN
    UPDATE dbo.SyndromeCategories
    SET LogoImageUrl = CASE
        WHEN Name = N'肝' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-1.png'
        WHEN Name = N'心' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-2.png'
        WHEN Name = N'肾' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-3.png'
        WHEN Name = N'肺' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-4.png'
        WHEN Name = N'脾胃' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-5.png'
        WHEN Name = N'胆' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-6.png'
        WHEN Name = N'小肠大肠' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-7.png'
        WHEN Name = N'膀胱三焦' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-8.png'
        WHEN Name = N'亚健康' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-9.png'
        WHEN Name = N'高频病症上' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-10.png'
        WHEN Name = N'高频病症下' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-11.png'
        WHEN Name = N'四高问题' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-12.png'
        WHEN Name = N'疼痛问题' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-13.png'
        WHEN Name = N'女性问题' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-14.png'
        WHEN Name = N'男性问题' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-15.png'
        WHEN Name = N'疑难病症' THEN N'http://img.tonictea.ipdns.vip/admin/category-logo/defaults/cat-primary-16.png'
        ELSE LogoImageUrl
    END
    WHERE Name IN (
        N'肝', N'心', N'肾', N'肺', N'脾胃', N'胆', N'小肠大肠', N'膀胱三焦',
        N'亚健康', N'高频病症上', N'高频病症下', N'四高问题',
        N'疼痛问题', N'女性问题', N'男性问题', N'疑难病症'
    );
END
GO
