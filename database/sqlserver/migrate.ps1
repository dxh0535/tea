param(
    [string]$ConnectionString = "",
    [string]$MigrationsPath = "",
    [switch]$DryRun
)

$ErrorActionPreference = "Stop"

function Get-ConfigConnectionString {
    $configPath = Join-Path $PSScriptRoot "..\..\src\TeaHealth.Api\appsettings.json"
    $resolvedConfigPath = Resolve-Path $configPath
    $config = Get-Content -LiteralPath $resolvedConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($config.ConnectionStrings -and $config.ConnectionStrings.TeaHealth) {
        return [string]$config.ConnectionStrings.TeaHealth
    }
    if ($config.Database -and $config.Database.SqlServer -and $config.Database.SqlServer.ConnectionString) {
        return [string]$config.Database.SqlServer.ConnectionString
    }
    throw "Database connection string was not found in appsettings.json."
}

function Split-SqlBatches([string]$SqlText) {
    $lines = $SqlText -split '\r?\n'
    $batches = New-Object System.Collections.Generic.List[string]
    $current = New-Object System.Text.StringBuilder
    foreach ($line in $lines) {
        if ($line.Trim() -match '(?i)^GO(\s+\d+)?$') {
            $batch = $current.ToString().Trim()
            if ($batch.Length -gt 0) {
                $batches.Add($batch)
            }
            [void]$current.Clear()
        }
        else {
            [void]$current.AppendLine($line)
        }
    }
    $lastBatch = $current.ToString().Trim()
    if ($lastBatch.Length -gt 0) {
        $batches.Add($lastBatch)
    }
    return $batches
}

function Invoke-SqlBatch([System.Data.SqlClient.SqlConnection]$Connection, [System.Data.SqlClient.SqlTransaction]$Transaction, [string]$Sql) {
    $command = $Connection.CreateCommand()
    $command.Transaction = $Transaction
    $command.CommandText = $Sql
    $command.CommandTimeout = 300
    [void]$command.ExecuteNonQuery()
}

function Invoke-SqlScalar([System.Data.SqlClient.SqlConnection]$Connection, [string]$Sql, [hashtable]$Parameters = @{}) {
    $command = $Connection.CreateCommand()
    $command.CommandText = $Sql
    foreach ($key in $Parameters.Keys) {
        [void]$command.Parameters.AddWithValue($key, $Parameters[$key])
    }
    return $command.ExecuteScalar()
}

if ([string]::IsNullOrWhiteSpace($ConnectionString)) {
    $ConnectionString = Get-ConfigConnectionString
}

if ([string]::IsNullOrWhiteSpace($MigrationsPath)) {
    $MigrationsPath = Join-Path $PSScriptRoot "migrations"
}

$resolvedMigrationsPath = Resolve-Path $MigrationsPath
$migrationFiles = Get-ChildItem -LiteralPath $resolvedMigrationsPath -Filter "*.sql" -File | Sort-Object Name

if ($migrationFiles.Count -eq 0) {
    Write-Host "No migration scripts found: $resolvedMigrationsPath"
    exit 0
}

$connection = New-Object System.Data.SqlClient.SqlConnection($ConnectionString)
$connection.Open()

try {
    $bootstrapSql = @"
IF OBJECT_ID(N'dbo.SchemaMigrations', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SchemaMigrations
    (
        Id NVARCHAR(120) NOT NULL CONSTRAINT PK_SchemaMigrations PRIMARY KEY,
        ScriptName NVARCHAR(260) NOT NULL,
        ScriptHash NVARCHAR(64) NOT NULL,
        AppliedAt DATETIME2 NOT NULL CONSTRAINT DF_SchemaMigrations_AppliedAt DEFAULT SYSUTCDATETIME()
    );
END
"@
    $migrationTableExists = [int](Invoke-SqlScalar $connection "SELECT CASE WHEN OBJECT_ID(N'dbo.SchemaMigrations', N'U') IS NULL THEN 0 ELSE 1 END")
    if (-not $DryRun -and $migrationTableExists -eq 0) {
        $bootstrapTransaction = $connection.BeginTransaction()
        try {
            Invoke-SqlBatch $connection $bootstrapTransaction $bootstrapSql
            $bootstrapTransaction.Commit()
            $migrationTableExists = 1
        }
        catch {
            $bootstrapTransaction.Rollback()
            throw
        }
    }

    foreach ($file in $migrationFiles) {
        $migrationId = [System.IO.Path]::GetFileNameWithoutExtension($file.Name)
        $sqlText = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8
        $sha256 = [System.Security.Cryptography.SHA256]::Create()
        try {
            $hashBytes = $sha256.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($sqlText))
        }
        finally {
            $sha256.Dispose()
        }
        $scriptHash = -join ($hashBytes | ForEach-Object { $_.ToString("x2") })
        $exists = if ($migrationTableExists -eq 1) {
            Invoke-SqlScalar $connection "SELECT COUNT(1) FROM dbo.SchemaMigrations WHERE Id = @Id" @{ "@Id" = $migrationId }
        }
        else {
            0
        }

        if ([int]$exists -gt 0) {
            Write-Host "Skipped already applied: $($file.Name)"
            continue
        }

        if ($DryRun) {
            Write-Host "Pending: $($file.Name)"
            continue
        }

        Write-Host "Applying: $($file.Name)"
        $transaction = $connection.BeginTransaction()
        try {
            foreach ($batch in Split-SqlBatches $sqlText) {
                Invoke-SqlBatch $connection $transaction $batch
            }

            $insert = $connection.CreateCommand()
            $insert.Transaction = $transaction
            $insert.CommandText = "INSERT INTO dbo.SchemaMigrations (Id, ScriptName, ScriptHash, AppliedAt) VALUES (@Id, @ScriptName, @ScriptHash, SYSUTCDATETIME())"
            [void]$insert.Parameters.AddWithValue("@Id", $migrationId)
            [void]$insert.Parameters.AddWithValue("@ScriptName", $file.Name)
            [void]$insert.Parameters.AddWithValue("@ScriptHash", $scriptHash)
            [void]$insert.ExecuteNonQuery()

            $transaction.Commit()
            Write-Host "Applied: $($file.Name)"
        }
        catch {
            $transaction.Rollback()
            Write-Error "Failed: $($file.Name). $($_.Exception.Message)"
            throw
        }
    }
}
finally {
    $connection.Close()
}
