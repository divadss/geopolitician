#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// Only create a new browser fixture. Never open a saved game or grant credits to a live account.
using WorldSim.Data;

var path = Path.GetFullPath(args[0]);
var days = int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
// The two-cabinet experiment needs 600 daily grants on this disposable account.
if (days is < 2 or > 600) throw new ArgumentOutOfRangeException(nameof(args));
if (Path.GetDirectoryName(path) != Path.GetFullPath(".local") ||
    !Path.GetFileName(path).StartsWith("browser-", StringComparison.Ordinal) ||
    !Guid.TryParseExact(Path.GetFileNameWithoutExtension(path)["browser-".Length..], "D", out _) ||
    Path.GetExtension(path) != ".db") throw new ArgumentException("Expected a disposable browser database.");
Directory.CreateDirectory(".local");
File.Open(path, FileMode.CreateNew).Dispose();
using var store = new SqliteRunStore(path);
var accounts = new SqliteAccountStore(store);
var now = DateTimeOffset.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "Europe/Prague").DateTime);
var id = accounts.SignIn("LocalTest", "test-reader", "Test Player", now.AddDays(1 - days), today.AddDays(1 - days));
for (var i = days - 2; i > 0; i--) accounts.Visit(id, today.AddDays(-i));
// The actual browser login earns the last grant.
