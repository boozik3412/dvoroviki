using System.Data;
using System.Reflection;
using System.Text.Json;
using Npgsql;
using NpgsqlTypes;

namespace Dvoroviki.R1;

public interface IR1Store : IAsyncDisposable
{
    Task<T> Transact<T>(Func<World,T> operation,CancellationToken cancel=default);
    Task<T> Read<T>(Func<World,T> operation,CancellationToken cancel=default);
    Task<byte[]> Backup(CancellationToken cancel=default);
    Task RestoreAdditive(byte[] snapshot,CancellationToken cancel=default);
}
public sealed class MemoryStore : IR1Store
{
    private World state=new();
    private readonly SemaphoreSlim gate=new(1,1);
    public async Task<T> Transact<T>(Func<World,T> operation,CancellationToken cancel=default)
    {
        await gate.WaitAsync(cancel);
        try {var next=Codec.Clone(state);T result=operation(next);if(JsonSerializer.Serialize(next,Codec.Json)!=JsonSerializer.Serialize(state,Codec.Json)){next.StorageRevision++;state=next;}return result;}
        finally {gate.Release();}
    }
    public async Task<T> Read<T>(Func<World,T> operation,CancellationToken cancel=default)
    {await gate.WaitAsync(cancel);try{return operation(Codec.Clone(state));}finally{gate.Release();}}
    public Task<byte[]> Backup(CancellationToken cancel=default)=>Read(s=>JsonSerializer.SerializeToUtf8Bytes(s,Codec.Json),cancel);
    public Task RestoreAdditive(byte[] snapshot,CancellationToken cancel=default)=>Transact(s=>
    {
        WorldBackup.Merge(s,JsonSerializer.Deserialize<World>(snapshot,Codec.Json)??throw new ApiFault("invalid_schema",400));
        return true;
    },cancel);
    public ValueTask DisposeAsync(){gate.Dispose();return ValueTask.CompletedTask;}
}
public sealed record PostgresOptions(string Host,int Port,string Database,string Username,string? PasswordFile,string Namespace)
{
    internal string ConnectionString()
    {
        if(!Database.StartsWith("dv_r1_20261020",StringComparison.Ordinal) || Namespace!="R1-SERVER-20261020-A01")throw new InvalidOperationException("Owned R1 database namespace required");
        if(Host!="127.0.0.1" && Host!="localhost" && !Host.StartsWith("dv-r1-20261020",StringComparison.Ordinal))throw new InvalidOperationException("Owned loopback/container PostgreSQL only");
        var b=new NpgsqlConnectionStringBuilder {Host=Host,Port=Port,Database=Database,Username=Username,Pooling=true,MaxPoolSize=20,Timeout=10,CommandTimeout=10,IncludeErrorDetail=false,ApplicationName="Dvoroviki.R1.fixture"};
        if(PasswordFile is not null)b.Password=File.ReadAllText(PasswordFile).TrimEnd('\r','\n'); // Runtime-only protected input, never logged.
        return b.ConnectionString;
    }
}
public sealed class PostgresStore : IR1Store
{
    private readonly NpgsqlDataSource source;
    private readonly string marker;
    private readonly Action<string>? fixtureFault;
    private PostgresStore(PostgresOptions options,Action<string>? fault){source=NpgsqlDataSource.Create(options.ConnectionString());marker=options.Namespace;fixtureFault=fault;}
    public static async Task<PostgresStore> Open(PostgresOptions options,Action<string>? fixtureFault=null,CancellationToken cancel=default)
    {
        var store=new PostgresStore(options,fixtureFault);
        try{await store.Initialize(cancel);return store;}catch{await store.DisposeAsync();throw;}
    }
    private async Task Initialize(CancellationToken cancel)
    {
        await using var connection=await source.OpenConnectionAsync(cancel);
        await using var tx=await connection.BeginTransactionAsync(cancel);
        string resource=Assembly.GetExecutingAssembly().GetManifestResourceNames().Single(n=>n.EndsWith("001_r1.sql",StringComparison.Ordinal));
        using var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)!);
        await using(var sql=new NpgsqlCommand(await reader.ReadToEndAsync(cancel),connection,tx))await sql.ExecuteNonQueryAsync(cancel);
        int newNamespace;
        await using(var insert=new NpgsqlCommand("INSERT INTO r1_metadata(id,namespace,schema_version) VALUES(1,$1,1) ON CONFLICT(id) DO NOTHING",connection,tx))
        {insert.Parameters.AddWithValue(marker);newNamespace=await insert.ExecuteNonQueryAsync(cancel);}
        await using(var check=new NpgsqlCommand("SELECT namespace,schema_version FROM r1_metadata WHERE id=1",connection,tx))
        {
            await using var row=await check.ExecuteReaderAsync(cancel);
            if(!await row.ReadAsync(cancel)||row.GetString(0)!=marker||row.GetInt32(1)!=1)throw new InvalidOperationException("Unknown R1 schema/marker; no migration or fallback");
        }
        if(newNamespace==1)
        {
            await using var seed=new NpgsqlCommand("INSERT INTO r1_state(id,storage_revision,body) VALUES(1,0,$1)",connection,tx);
            seed.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(new World(),Codec.Json));await seed.ExecuteNonQueryAsync(cancel);
        }
        else
        {
            await using var root=new NpgsqlCommand("SELECT count(*) FROM r1_state WHERE id=1",connection,tx);
            if((long)(await root.ExecuteScalarAsync(cancel)??0L)!=1)throw new InvalidOperationException("Missing R1 state in existing namespace; no empty-profile fallback");
        }
        await tx.CommitAsync(cancel);
    }
    public async Task<T> Read<T>(Func<World,T> operation,CancellationToken cancel=default)
    {
        await using var connection=await source.OpenConnectionAsync(cancel);
        await using var read=new NpgsqlCommand("SELECT body::text FROM r1_state WHERE id=1",connection);
        string body=(string)(await read.ExecuteScalarAsync(cancel)??throw new InvalidOperationException("Missing owned R1 root"));
        return operation(JsonSerializer.Deserialize<World>(body,Codec.Json)!);
    }
    public async Task<T> Transact<T>(Func<World,T> operation,CancellationToken cancel=default)
    {
        for(int attempt=0;;attempt++)
        {
            await using var connection=await source.OpenConnectionAsync(cancel);
            // One authoritative root row is locked for the entire CPU-only mutation. READ COMMITTED
            // sees the newest row after waiting; the lock + unique mirrors serialize quotas without SSI retry storms.
            await using var tx=await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted,cancel);
            try
            {
                await using var read=new NpgsqlCommand("SELECT body::text FROM r1_state WHERE id=1 FOR UPDATE",connection,tx);
                string stored=(string)(await read.ExecuteScalarAsync(cancel)??throw new InvalidOperationException("Missing owned R1 state"));
                World original=JsonSerializer.Deserialize<World>(stored,Codec.Json)!;
                string before=JsonSerializer.Serialize(original,Codec.Json); // JSONB canonical key order is not serializer order.
                World next=Codec.Clone(original);
                T result=operation(next); // Pure/CPU mutation only: no socket/provider/file calls while row lock held.
                string changed=JsonSerializer.Serialize(next,Codec.Json);
                if(changed!=before)
                {
                    next.StorageRevision++;
                    changed=JsonSerializer.Serialize(next,Codec.Json);
                    await PersistGuards(connection,tx,original,next,cancel);
                    await using var save=new NpgsqlCommand("UPDATE r1_state SET storage_revision=$1,body=$2 WHERE id=1",connection,tx);
                    save.Parameters.AddWithValue(next.StorageRevision);save.Parameters.AddWithValue(NpgsqlDbType.Jsonb,changed);
                    await save.ExecuteNonQueryAsync(cancel);
                }
                fixtureFault?.Invoke("before_commit");
                await tx.CommitAsync(cancel);
                fixtureFault?.Invoke("after_commit");
                return result;
            }
            catch(PostgresException e) when(e.SqlState=="40001" && attempt<3)
            {await tx.RollbackAsync(cancel);} // Only a confirmed aborted serialization failure; never a timed-out/unknown commit.
        }
    }
    private static async Task PersistGuards(NpgsqlConnection c,NpgsqlTransaction tx,World before,World world,CancellationToken cancel)
    {
        // Mirrors are updated by differences, not by replaying the entire ledger on each request.
        foreach(Guid id in before.Outbox.Keys.Except(world.Outbox.Keys))
        {await using var d=new NpgsqlCommand("DELETE FROM r1_outbox WHERE receipt_id=$1",c,tx);d.Parameters.AddWithValue(id);await d.ExecuteNonQueryAsync(cancel);}
        foreach(Guid id in before.Receipts.Keys.Except(world.Receipts.Keys))
        {await using var d=new NpgsqlCommand("DELETE FROM r1_receipts WHERE receipt_id=$1",c,tx);d.Parameters.AddWithValue(id);await d.ExecuteNonQueryAsync(cancel);}
        foreach(string key in before.Commands.Keys.Except(world.Commands.Keys))
        {string[] ids=key.Split('|');await using var d=new NpgsqlCommand("DELETE FROM r1_commands WHERE subject_id=$1 AND command_id=$2",c,tx);d.Parameters.AddWithValue(Guid.Parse(ids[0]));d.Parameters.AddWithValue(Guid.Parse(ids[1]));await d.ExecuteNonQueryAsync(cancel);}
        foreach(var p in world.Commands.Where(p=>!before.Commands.ContainsKey(p.Key)))
        {
            string[] key=p.Key.Split('|');if(key.Length!=2)throw new InvalidOperationException("Typed command journal key");
            await using var cmd=new NpgsqlCommand("INSERT INTO r1_commands(subject_id,command_id,payload_hash,response) VALUES($1,$2,$3,$4) ON CONFLICT(subject_id,command_id) DO NOTHING",c,tx);
            cmd.Parameters.AddWithValue(Guid.Parse(key[0]));cmd.Parameters.AddWithValue(Guid.Parse(key[1]));cmd.Parameters.AddWithValue(p.Value.PayloadHash);
            cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(p.Value,Codec.Json));await cmd.ExecuteNonQueryAsync(cancel);
        }
        foreach(ReceiptData r in world.Receipts.Values.Where(r=>!before.Receipts.ContainsKey(r.Id)))
        {
            await using var cmd=new NpgsqlCommand("INSERT INTO r1_receipts(receipt_id,profile_id,event_id,source_key,body) VALUES($1,$2,$3,$4,$5) ON CONFLICT(receipt_id) DO NOTHING",c,tx);
            cmd.Parameters.AddWithValue(r.Id);cmd.Parameters.AddWithValue(r.ProfileId);cmd.Parameters.AddWithValue(r.EventId);cmd.Parameters.AddWithValue(r.SourceKey);
            cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(r,Codec.Json));await cmd.ExecuteNonQueryAsync(cancel);
        }
        foreach(OutboxData o in world.Outbox.Values.Where(o=>!before.Outbox.TryGetValue(o.ReceiptId,out var old)||old.Acked!=o.Acked))
        {
            await using var cmd=new NpgsqlCommand("INSERT INTO r1_outbox(receipt_id,profile_id,acked,body) VALUES($1,$2,$3,$4) ON CONFLICT(receipt_id) DO UPDATE SET acked=EXCLUDED.acked",c,tx);
            cmd.Parameters.AddWithValue(o.ReceiptId);cmd.Parameters.AddWithValue(o.ProfileId);cmd.Parameters.AddWithValue(o.Acked);
            cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,JsonSerializer.Serialize(o,Codec.Json));await cmd.ExecuteNonQueryAsync(cancel);
        }
        foreach(Guid id in world.DeletedProfiles.Except(before.DeletedProfiles))
        {
            await using(var tomb=new NpgsqlCommand("INSERT INTO r1_tombstones(kind,subject) VALUES('profile',$1) ON CONFLICT DO NOTHING",c,tx)){tomb.Parameters.AddWithValue(id.ToString("D"));await tomb.ExecuteNonQueryAsync(cancel);}
        }
        foreach(string fingerprint in world.DeletedCredentials.Except(before.DeletedCredentials))
        {
            await using var tomb=new NpgsqlCommand("INSERT INTO r1_tombstones(kind,subject) VALUES('credential',$1) ON CONFLICT DO NOTHING",c,tx);
            tomb.Parameters.AddWithValue(fingerprint);await tomb.ExecuteNonQueryAsync(cancel);
        }
    }
    public Task<byte[]> Backup(CancellationToken cancel=default)=>Read(s=>JsonSerializer.SerializeToUtf8Bytes(s,Codec.Json),cancel);
    public async Task RestoreAdditive(byte[] snapshot,CancellationToken cancel=default)
    {
        World backup=JsonSerializer.Deserialize<World>(snapshot,Codec.Json)??throw new ApiFault("invalid_schema",400);
        await Transact(world=>
        {
            WorldBackup.Merge(world,backup);
            return true;
        },cancel);
    }
    public ValueTask DisposeAsync()=>source.DisposeAsync();
}
public static class WorldBackup
{
    public static void Merge(World current,World backup)
    {
        var deleted=current.DeletedProfiles.Union(backup.DeletedProfiles).ToHashSet();
        var credentials=current.DeletedCredentials.Union(backup.DeletedCredentials).ToHashSet();
        bool fresh=current.StorageRevision<=1 && current.Accounts.Count==0 && current.Commands.Count==0 && current.Matches.Count==0 && current.Receipts.Count==0;
        if(fresh)
        {
            R1Engine.Adopt(current,Codec.Clone(backup));
            foreach(var session in current.Sessions.Values)session.Revoked=true; // Restore never revives a bearer.
        }
        else if(backup.StorageRevision>current.StorageRevision)throw new ApiFault("restore_requires_fresh_owned_store",409);
        current.DeletedProfiles.UnionWith(deleted);current.DeletedCredentials.UnionWith(credentials);
        foreach(var a in current.Accounts.Values.Where(a=>credentials.Contains(a.CredentialFingerprint)).ToArray())R1Engine.DeleteAccount(current,a);
        foreach(Guid id in deleted)R1Engine.DeleteProfile(current,id);
    }
}
