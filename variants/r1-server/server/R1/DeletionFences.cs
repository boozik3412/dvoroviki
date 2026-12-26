using System.Text.Json;

namespace Dvoroviki.R1;

public sealed class DeletionFences
{
    public string Namespace {get;set;}="R1-SERVER-20261020-A01";
    public long StorageRevision {get;set;}
    public Guid OriginId {get;set;}
    public HashSet<Guid> Profiles {get;set;}=[];
    public HashSet<string> Credentials {get;set;}=[];
}
public static class GuardedRestore
{
    // Export after deleting/rekeying; keep this minimal fence journal independently of older full backups.
    public static Task<byte[]> ExportFences(IR1Store source)=>source.Read(w=>JsonSerializer.SerializeToUtf8Bytes(new DeletionFences
        {StorageRevision=w.StorageRevision,Profiles=w.DeletedProfiles,Credentials=w.DeletedCredentials,OriginId=w.OriginId},Codec.Json));
    public static Task Restore(IR1Store target,byte[] snapshot,byte[] latestDeletionFences)
    {
        World backup=JsonSerializer.Deserialize<World>(snapshot,Codec.Json)??throw new ApiFault("backup_invalid",400);
        DeletionFences fences=JsonSerializer.Deserialize<DeletionFences>(latestDeletionFences,Codec.Json)??throw new ApiFault("deletion_fences_invalid",400);
        if(fences.Namespace!="R1-SERVER-20261020-A01"||fences.OriginId!=backup.OriginId||fences.StorageRevision<backup.StorageRevision||fences.Profiles.Contains(Guid.Empty)||fences.Credentials.Any(c=>c.Length!=64||!c.All(Uri.IsHexDigit)))throw new ApiFault("deletion_fences_stale",409);
        return target.Transact(w=>
        {
            w.DeletedProfiles.UnionWith(fences.Profiles);w.DeletedCredentials.UnionWith(fences.Credentials);
            WorldBackup.Merge(w,backup);return true;
        });
    }
}
