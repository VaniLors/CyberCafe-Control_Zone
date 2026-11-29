using CyberCafe.Data;
using CyberCafe.Server;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Tests;

internal sealed class TestTimeProvider : TimeProvider
{
    private DateTimeOffset _now;

    public TestTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan time) => _now = _now.Add(time);
}

internal sealed class TestDbFactory : IDbContextFactory<CafeDbContext>, IAsyncDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<CafeDbContext> _options;

    private TestDbFactory(SqliteConnection connection, DbContextOptions<CafeDbContext> options)
    {
        _connection = connection;
        _options = options;
    }

    public static async Task<TestDbFactory> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<CafeDbContext>()
            .UseSqlite(connection)
            .Options;

        var factory = new TestDbFactory(connection, options);

        await using var db = factory.CreateDbContext();
        await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);

        return factory;
    }

    /// <summary>Base física para probar fallos reales de escritura de SQLite.</summary>
    public static async Task<TestDbFactory> CreateFileAsync(string path)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        };

        var connection = new SqliteConnection(builder.ToString());
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<CafeDbContext>()
            .UseSqlite(connection)
            .Options;

        var factory = new TestDbFactory(connection, options);

        await using var db = factory.CreateDbContext();
        await DatabaseInitializer.InitializeAsync(db, seedDefaultAssets: false);

        return factory;
    }

    /// <summary>Abre la misma base en modo de solo lectura, como haría un permiso mal puesto.</summary>
    public static TestDbFactory CreateReadOnly(string path)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        };

        var connection = new SqliteConnection(builder.ToString());
        connection.Open();

        var options = new DbContextOptionsBuilder<CafeDbContext>()
            .UseSqlite(connection)
            .Options;

        return new TestDbFactory(connection, options);
    }

    public CafeDbContext CreateDbContext() => new(_options);

    public Task<CafeDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateDbContext());

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}

internal sealed class CapturingHubContext : IHubContext<AgentHub>
{
    public CapturingClientProxy Proxy { get; } = new();

    public IHubClients Clients => new FakeHubClients(Proxy);

    public IGroupManager Groups => new FakeGroupManager();

    private sealed class FakeHubClients : IHubClients
    {
        private readonly IClientProxy _proxy;

        public FakeHubClients(IClientProxy proxy) => _proxy = proxy;

        public IClientProxy All => _proxy;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Client(string connectionId) => _proxy;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _proxy;
        public IClientProxy Group(string groupName) => _proxy;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _proxy;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _proxy;
        public IClientProxy User(string userId) => _proxy;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _proxy;
    }

    private sealed class FakeGroupManager : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}

internal sealed class CapturingClientProxy : IClientProxy
{
    public List<(string Method, object?[] Args)> Messages { get; } = [];

    public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default)
    {
        Messages.Add((method, args));
        return Task.CompletedTask;
    }
}
