#nullable enable
using System;
using System.IO;
using System.Text;
using Dvoroviki.Arenas.ChalkDuel;

namespace Dvoroviki.HeadquartersDelivery.Client
{
    /// <summary>Only the owned synthetic route, never the default PlayerPrefs save.</summary>
    public sealed class LocalChalkDuelSaveStore : IChalkDuelSaveStore
    {
        public const int MaximumSaveBytes = 131200;
        private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        private readonly string root,path,slot;
        private readonly bool heroScene;
        private readonly bool syntheticWalkScene;

        public LocalChalkDuelSaveStore(string ownedRoot,string slot,bool heroScene=false,bool syntheticWalkScene=false)
        {
            if(slot!="A" && slot!="B") throw new ArgumentOutOfRangeException(nameof(slot));
            this.slot=slot;
            this.heroScene=heroScene;
            this.syntheticWalkScene=syntheticWalkScene;
            root=ResolveRoot(ownedRoot);
            path=Path.GetFullPath(Path.Combine(root,"chalk-duel-"+slot+".json"));
            if(!path.StartsWith(root+Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
                throw new IOException("Duel save path escaped the synthetic slot.");
        }

        public bool TryRead(out string? json)
        {
            VerifyTarget();
            if(!File.Exists(path)){json=null;return false;}
            byte[] bytes;
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
            {
                if(input.Length>MaximumSaveBytes)
                    throw new InvalidDataException("Synthetic duel save exceeds the byte limit.");
                bytes=new byte[(int)input.Length];
                int offset=0;
                while(offset<bytes.Length)
                {
                    int count=input.Read(bytes,offset,bytes.Length-offset);
                    if(count==0) throw new EndOfStreamException("Synthetic duel save changed during read.");
                    offset+=count;
                }
                if(input.ReadByte()!=-1)
                    throw new InvalidDataException("Synthetic duel save grew during read.");
            }
            string envelope=Utf8.GetString(bytes);
            string prefix=EnvelopePrefix();
            if(!envelope.StartsWith(prefix,StringComparison.Ordinal) ||
                !envelope.EndsWith("}",StringComparison.Ordinal))
                throw new InvalidDataException("Synthetic duel save has no matching slot binding; file preserved.");
            json=envelope.Substring(prefix.Length,envelope.Length-prefix.Length-1);
            if(json.Length>32768)
                throw new InvalidDataException("Synthetic duel payload exceeds the decoder limit.");
            return true;
        }

        public void Write(string json)
        {
            if(string.IsNullOrWhiteSpace(json)) throw new ArgumentException("Save JSON is required.",nameof(json));
            if(json.Length>32768) throw new ArgumentException("Save JSON exceeds the decoder limit.",nameof(json));
            VerifyTarget();
            Directory.CreateDirectory(root);
            VerifyTarget();
            string pending=Path.Combine(root,"chalk-duel-pending-"+Guid.NewGuid().ToString("N")+".tmp");
            byte[] bytes=Utf8.GetBytes(EnvelopePrefix()+json+"}");
            if(bytes.Length>MaximumSaveBytes)
                throw new ArgumentException("Save JSON exceeds the byte limit.",nameof(json));
            using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {output.Write(bytes,0,bytes.Length);output.Flush(true);}
            VerifyTarget();
            if(File.Exists(path)) File.Replace(pending,path,null);
            else File.Move(pending,path);
            VerifyTarget();
            if(!TryRead(out string? readback) || !string.Equals(json,readback,StringComparison.Ordinal))
                throw new IOException("Synthetic duel save readback mismatch.");
        }

        public void Delete()
        {
            VerifyTarget();
            if(TryRead(out _)) File.Delete(path);
        }

        private string EnvelopePrefix() =>
            "{\"local_route_schema\":1,\"slot\":\""+slot+"\",\"payload\":";

        private void VerifyTarget()
        {
            ResolveRoot(root);
            if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Synthetic duel save target is a reparse point.");
        }

        private string ResolveRoot(string ownedRoot)
        {
            if (syntheticWalkScene)
            {
#if UNITY_ANDROID && !UNITY_EDITOR && DV_OFFLINE_MVP
                // Normal Android training retains the strict durable MVP namespace,
                // without compiling a dependency on the excluded synthetic walk driver.
                return Dvoroviki.WalkConsumer.Client.MvpLocalState.ValidateRoot(ownedRoot);
#elif UNITY_EDITOR || DV_OFFLINE_MVP
                return Dvoroviki.WalkConsumer.Client.WalkConsumerDemoRoot.ValidateOwnedRoot(ownedRoot);
#else
                throw new InvalidOperationException("Synthetic route is Editor-only.");
#endif
            }
            return heroScene ? HeadquartersDeliveryRoot.ResolveHeroSaveRoot(ownedRoot) :
                HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(ownedRoot);
        }
    }
}
