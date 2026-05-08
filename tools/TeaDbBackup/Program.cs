using Microsoft.Data.SqlClient;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: TeaDbBackup <connection-string> <backup-file>");
    return 2;
}

var connectionString = args[0];
var backupFile = Path.GetFullPath(args[1]);
Directory.CreateDirectory(Path.GetDirectoryName(backupFile) ?? Environment.CurrentDirectory);

var builder = new SqlConnectionStringBuilder(connectionString);
var databaseName = builder.InitialCatalog;
if (string.IsNullOrWhiteSpace(databaseName))
{
    Console.Error.WriteLine("Connection string must include Database/Initial Catalog.");
    return 2;
}

builder.InitialCatalog = "master";
await using var connection = new SqlConnection(builder.ConnectionString);
await connection.OpenAsync();

await using var command = connection.CreateCommand();
command.CommandTimeout = 0;
command.CommandText = $"""
BACKUP DATABASE [{databaseName.Replace("]", "]]")}]
TO DISK = @BackupFile
WITH INIT, COPY_ONLY, COMPRESSION, STATS = 10;
""";
command.Parameters.AddWithValue("@BackupFile", backupFile);

Console.WriteLine($"开始备份数据库 {databaseName} -> {backupFile}");
await command.ExecuteNonQueryAsync();

var fileInfo = new FileInfo(backupFile);
Console.WriteLine($"备份完成：{fileInfo.FullName}");
Console.WriteLine($"文件大小：{fileInfo.Length} bytes");
return 0;
