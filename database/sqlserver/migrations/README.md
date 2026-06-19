# SQL Server 迁移脚本目录

这里放正式服务器后续升级用的数据库迁移脚本。
生产发布时先备份数据库，再执行本目录迁移，最后启动新版 API；API 启动只做结构校验，不自动执行主建表脚本。

命名规则：

```text
003_schema_migrations_baseline.sql
004_add_xxx_column.sql
005_create_xxx_table.sql
```

要求：

- 每个脚本只做一个清晰变更。
- 脚本必须尽量可重复执行，例如先判断字段、表、索引是否存在。
- 禁止静默截断正式数据。
- 涉及大表、删除字段、改字段类型时，先备份数据库并在测试库执行。
- 已经在正式库执行过的脚本不要修改内容，新增脚本继续往后编号。

执行方式：

```powershell
cd D:\codex\tea
powershell -ExecutionPolicy Bypass -File .\database\sqlserver\migrate.ps1
```

执行记录会写入正式库的 `dbo.SchemaMigrations` 表。
