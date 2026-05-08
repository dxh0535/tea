"use strict";

const fs = require("fs");
const path = require("path");
const { execFileSync } = require("child_process");

const storageDir = path.join(__dirname, "..", "storage");
const stateBufferPath = path.join(storageDir, "mssql-state-buffer.json");

function psEscape(value) {
  return String(value).replace(/'/g, "''");
}

function getConfig() {
  return {
    server: process.env.TEA_DB_SERVER || "localhost",
    database: process.env.TEA_DB_NAME || "tea",
    user: process.env.TEA_DB_USER || "tea",
    password: process.env.TEA_DB_PASSWORD || "tea@635241",
    encrypt: process.env.TEA_DB_ENCRYPT === "true" ? "True" : "False",
    trustServerCertificate: process.env.TEA_DB_TRUST_CERT === "false" ? "False" : "True",
    timeout: process.env.TEA_DB_TIMEOUT || "5"
  };
}

function runPowerShell(innerScript) {
  const config = getConfig();
  const connectionString =
    `Server=${config.server};Database=${config.database};User ID=${config.user};Password=${config.password};` +
    `Encrypt=${config.encrypt};TrustServerCertificate=${config.trustServerCertificate};Connection Timeout=${config.timeout};`;
  const script = `
    $ErrorActionPreference = 'Stop'
    Add-Type -AssemblyName System.Data
    $connectionString = '${psEscape(connectionString)}'
    $conn = New-Object System.Data.SqlClient.SqlConnection $connectionString
    try {
      $conn.Open()
      ${innerScript}
    } finally {
      if ($conn.State -eq 'Open') { $conn.Close() }
    }
  `;

  return execFileSync("powershell.exe", ["-NoProfile", "-Command", script], {
    encoding: "utf8",
    stdio: ["ignore", "pipe", "pipe"]
  });
}

function ensureStateTable() {
  runPowerShell(`
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = @"
IF OBJECT_ID('dbo.AppState', 'U') IS NULL
BEGIN
  CREATE TABLE dbo.AppState (
    AppKey NVARCHAR(100) NOT NULL PRIMARY KEY,
    JsonContent NVARCHAR(MAX) NOT NULL,
    UpdatedAt DATETIME2 NOT NULL DEFAULT SYSUTCDATETIME()
  )
END
"@
    $cmd.ExecuteNonQuery() | Out-Null
  `);
}

function canUseMssql() {
  try {
    ensureStateTable();
    return true;
  } catch (_error) {
    return false;
  }
}

function loadStateJson() {
  ensureStateTable();
  return runPowerShell(`
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = "SELECT JsonContent FROM dbo.AppState WHERE AppKey = @key"
    $null = $cmd.Parameters.Add("@key", [System.Data.SqlDbType]::NVarChar, 100)
    $cmd.Parameters["@key"].Value = "tea-platform"
    $result = $cmd.ExecuteScalar()
    if ($null -ne $result) {
      [Console]::Out.Write($result.ToString())
    }
  `);
}

function saveStateJson(json) {
  ensureStateTable();
  fs.mkdirSync(storageDir, { recursive: true });
  fs.writeFileSync(stateBufferPath, json, "utf8");
  runPowerShell(`
    $json = Get-Content -Raw -LiteralPath '${psEscape(stateBufferPath)}'
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = @"
IF EXISTS (SELECT 1 FROM dbo.AppState WHERE AppKey = @key)
BEGIN
  UPDATE dbo.AppState SET JsonContent = @json, UpdatedAt = SYSUTCDATETIME() WHERE AppKey = @key
END
ELSE
BEGIN
  INSERT INTO dbo.AppState (AppKey, JsonContent, UpdatedAt) VALUES (@key, @json, SYSUTCDATETIME())
END
"@
    $null = $cmd.Parameters.Add("@key", [System.Data.SqlDbType]::NVarChar, 100)
    $cmd.Parameters["@key"].Value = "tea-platform"
    $null = $cmd.Parameters.Add("@json", [System.Data.SqlDbType]::NVarChar, -1)
    $cmd.Parameters["@json"].Value = $json
    $cmd.ExecuteNonQuery() | Out-Null
  `);
}

module.exports = {
  canUseMssql,
  loadStateJson,
  saveStateJson,
  getConfig
};
