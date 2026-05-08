# 正式服务器数据库升级说明

## 什么时候需要执行

当后端新增表、字段、索引，或调整字段长度时，需要把对应 SQL 迁移脚本上传到正式服务器执行。

## 固定流程

1. 先备份正式数据库。
2. 上传最新代码和 `database/sqlserver/migrations` 目录。
3. 在服务器项目根目录执行：

```powershell
cd D:\codex\tea
powershell -ExecutionPolicy Bypass -File .\database\sqlserver\migrate.ps1
```

4. 确认输出没有失败。
5. 重启 API。

## 查看已经执行过的迁移

```sql
SELECT Id, ScriptName, ScriptHash, AppliedAt
FROM dbo.SchemaMigrations
ORDER BY AppliedAt;
```

## 只预览将要执行哪些脚本

```powershell
powershell -ExecutionPolicy Bypass -File .\database\sqlserver\migrate.ps1 -DryRun
```

## 指定正式库连接串

如果正式服务器的 `appsettings.json` 不在当前项目目录，或你想手工指定连接串：

```powershell
powershell -ExecutionPolicy Bypass -File .\database\sqlserver\migrate.ps1 -ConnectionString "Server=.;Database=tea;User ID=tea;Password=你的密码;Encrypt=False;TrustServerCertificate=True;"
```

## 新增迁移脚本规范

- 文件放在 `database/sqlserver/migrations`。
- 编号递增，例如 `004_add_member_remark.sql`。
- 已经执行到正式库的脚本不要再改内容。
- 不确定是否会影响历史数据时，先在测试库执行。

示例：

```sql
IF COL_LENGTH(N'dbo.Members', N'Remark') IS NULL
BEGIN
    ALTER TABLE dbo.Members ADD Remark NVARCHAR(300) NOT NULL CONSTRAINT DF_Members_Remark DEFAULT N'';
END
GO
```
