# Codex 项目执行规则

本项目是可信任的本地开发项目，可以直接读取、修改、构建和测试。优先使用 PowerShell、cmd、git、npm、dotnet 等正常命令；不要因为一次 PowerShell 失败就绕到 Node REPL 读文件或执行命令。如果命令被 Windows sandbox 拦截，应提示需要调整 Codex 权限。

## 项目结构

- 后端主路径：`src/TeaHealth.Api`，技术栈为 .NET 10 / ASP.NET Core / SQL Server。
- 后台管理端：`apps/tea-web`，Vue + Vite，端口 `5173`。
- 会员端：`apps/tea-member-mobile`，Vue + Vite，端口 `5174`。
- 顾问端：`apps/tea-consultant`，Vue + Vite，端口 `5175`。
- 数据库脚本：`database/sqlserver`，正式迁移目录为 `database/sqlserver/migrations`。
- 启停脚本：`tools/restart-all.ps1`、`tools/stop-all.ps1`、根目录 `start-all.cmd` / `stop-all.cmd`。

## 性能优先规则

- 禁止默认全量扫描。不要递归扫描 `node_modules`、`bin`、`obj`、`dist`、`build`、`.git`、`logs`、`storage`、`coverage`、`.tmp-build`、`.dotnet-home`。
- 查找优先用 `rg` 和精确路径；只在目标目录搜索，例如 `rg "关键词" apps/tea-member-mobile/src`。
- 日志默认只读尾部，例如 `Get-Content tools\logs\api-error.log -Tail 80`；不要整文件读取大日志。
- 不要重复运行 `npm install`、`dotnet restore`。只有依赖文件变化、依赖缺失或用户明确要求时才执行。
- 不要默认运行根目录 `npm run build` 或全量三端构建。只验证受影响的 app 或 API。
- 不要默认执行数据库迁移。先用 `-DryRun` 检查；只有用户明确要求、或 API 启动校验明确缺表/缺字段时，才执行正式迁移。

## 最小验证命令

- API 编译：
  `dotnet build src/TeaHealth.Api/TeaHealth.Api.csproj --no-restore /m:1 -o .tmp-build/api-check`
- API 健康检查：
  `Invoke-WebRequest -UseBasicParsing http://localhost:5188/api/bootstrap`
- 后台管理端构建：
  `npm --prefix apps/tea-web run build`
- 会员端构建：
  `npm --prefix apps/tea-member-mobile run build`
- 顾问端构建：
  `npm --prefix apps/tea-consultant run build`
- 数据库迁移检查：
  `powershell -ExecutionPolicy Bypass -File .\database\sqlserver\migrate.ps1 -DryRun`
- 数据库正式迁移：
  `powershell -ExecutionPolicy Bypass -File .\database\sqlserver\migrate.ps1`

## 启动与重启

- 全量启动仍使用：`.\start-all.cmd`。
- 全量停止使用：`.\stop-all.cmd`。
- 只重启 API：
  `powershell -ExecutionPolicy Bypass -File .\tools\restart-all.ps1 -Only api`
- 只重启后台：
  `powershell -ExecutionPolicy Bypass -File .\tools\restart-all.ps1 -Only admin -SkipBuild`
- 只重启会员端：
  `powershell -ExecutionPolicy Bypass -File .\tools\restart-all.ps1 -Only member -SkipBuild`
- 只重启顾问端：
  `powershell -ExecutionPolicy Bypass -File .\tools\restart-all.ps1 -Only consultant -SkipBuild`

日常小改优先用单服务重启。只有跨端联调、发布前验证或用户要求“全部启动”时，才使用全量启动。

## 工作方式

1. 先看相关文件，不做无目的全库搜索。
2. 修改前说明会改哪些模块。
3. 每次只改与任务直接相关的文件，不整理无关格式。
4. 验证时采用最小命令；如果必须扩大验证范围，说明原因。
5. 工作区可能有用户未提交改动，不能回滚或覆盖无关改动。
