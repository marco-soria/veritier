using System.Net;
using System.Net.Sockets;
using System.Text;
using Npgsql;

namespace VeriTier.Api.IntegrationTests;

internal enum LineState
{
    Open,

    /// <summary>Ends every connection, also a new one.</summary>
    Cut,

    /// <summary>Takes connections and never answers.</summary>
    Silent,

    /// <summary>Answers every connection as PostgreSQL does while it starts.</summary>
    Starting,

    /// <summary>Ends the connection when it should carry a COMMIT, which never arrives.</summary>
    LosesCommit,

    /// <summary>Ends the connection after the COMMIT was done and before its answer arrives.</summary>
    LosesCommitAnswer,
}

/// <summary>A line to a database that a test can break at an exact moment.</summary>
internal sealed class DatabaseLine : IAsyncDisposable
{
    // With its end, or it would also be found in READ COMMITTED.
    private static readonly byte[] _commit = Encoding.ASCII.GetBytes("COMMIT\0");

    private readonly CancellationTokenSource _end = new();
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Lock _gate = new();
    private readonly List<TcpClient> _clients = [];
    private readonly string _host;
    private readonly int _port;
    private readonly Task _accepting;
    private LineState _state;
    private int _accepted;
    private int _open;
    private int _mostOpen;

    public DatabaseLine(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        (_host, _port) = (builder.Host!, builder.Port);
        _listener.Start();
        builder.Host = "127.0.0.1";
        builder.Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        // The proxy reads the statements.
        builder.SslMode = SslMode.Disable;
        ConnectionString = builder.ConnectionString;
        _accepting = AcceptAsync();
    }

    public string ConnectionString { get; }

    /// <summary>How many connections were opened.</summary>
    public int Accepted => Volatile.Read(ref _accepted);

    /// <summary>The most connections that were open at the same time.</summary>
    public int MostOpen => Volatile.Read(ref _mostOpen);

    public void Set(LineState state)
    {
        lock (_gate)
        {
            _state = state;
            if (state is LineState.Cut or LineState.Starting)
            {
                _clients.ForEach(client => client.Dispose());
                _clients.Clear();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _end.CancelAsync();
        Set(LineState.Cut);
        _listener.Dispose();
        await _accepting;
        _end.Dispose();
    }

    private LineState State()
    {
        lock (_gate)
        {
            return _state;
        }
    }

    private async Task AcceptAsync()
    {
        while (!_end.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(_end.Token);
                Interlocked.Increment(ref _accepted);
                // Only this loop writes it.
                Volatile.Write(ref _mostOpen, Math.Max(_mostOpen, Interlocked.Increment(ref _open)));
                lock (_gate)
                {
                    _clients.Add(client);
                }

                _ = ServeAsync(client);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using (client)
            {
                var near = client.GetStream();
                switch (State())
                {
                    case LineState.Cut:
                        return;
                    case LineState.Starting:
                        await near.ReadAtLeastAsync(new byte[1024], 1, cancellationToken: _end.Token);
                        var fields = Encoding.ASCII.GetBytes("SFATAL\0VFATAL\0C57P03\0Mthe database system is starting up\0\0");
                        await near.WriteAsync((byte[])[(byte)'E', 0, 0, 0, (byte)(fields.Length + 4), .. fields], _end.Token);
                        return;
                }

                using var server = new TcpClient();
                await server.ConnectAsync(_host, _port, _end.Token);
                var far = server.GetStream();
                await Task.WhenAny(CopyAsync(near, far, isFromApi: true), CopyAsync(far, near, isFromApi: false));
            }
        }
        catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // The connection ended, which is what this class is for.
        }
        finally
        {
            Interlocked.Decrement(ref _open);
        }
    }

    private async Task CopyAsync(NetworkStream from, NetworkStream to, bool isFromApi)
    {
        var buffer = new byte[64 * 1024];
        int count;
        while ((count = await from.ReadAsync(buffer, _end.Token)) > 0)
        {
            var state = State();
            if (state == LineState.Silent)
            {
                continue;
            }

            if (isFromApi && state is (LineState.LosesCommit or LineState.LosesCommitAnswer)
                && buffer.AsSpan(0, count).IndexOf(_commit) >= 0)
            {
                if (state == LineState.LosesCommitAnswer)
                {
                    await to.WriteAsync(buffer.AsMemory(0, count), _end.Token);
                    // The server answers after the commit. The other direction must not carry it.
                    Set(LineState.Silent);
                    await Task.Delay(TimeSpan.FromSeconds(1), _end.Token);
                }

                Set(LineState.Cut);
                return;
            }

            await to.WriteAsync(buffer.AsMemory(0, count), _end.Token);
        }
    }
}
