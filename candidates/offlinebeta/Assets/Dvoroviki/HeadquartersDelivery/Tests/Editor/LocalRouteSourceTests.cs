#nullable enable
using System;
using System.IO;
using System.Text;
using Dvoroviki.Arenas.ChalkDuel;
using Dvoroviki.HeadquartersDelivery.Client;
using Dvoroviki.HeadquartersDelivery.Client.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Dvoroviki.HeadquartersDelivery.Tests.Editor
{
    public sealed class LocalRouteSourceTests
    {
        [Test]
        public void MaterializeNewSceneWithoutOverwritingExistingSource()
        {
            string path=Path.GetFullPath(Path.Combine(Application.dataPath,
                HeadquartersDeliveryRoot.ScenePath.Substring(7)));
            if(!File.Exists(path)) LocalRouteSceneBuilder.Build();
            Assert.IsTrue(File.Exists(path));
            AssetDatabase.ImportAsset(HeadquartersDeliveryRoot.ScenePath);
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(
                HeadquartersDeliveryRoot.ScenePath));
            Assert.Throws<InvalidOperationException>(()=>LocalRouteSceneBuilder.Build(),
                "A second build must never overwrite the existing scene.");
        }

        [Test]
        public void SyntheticSaveRootRequiresAnOwnedChildAndRejectsEscape()
        {
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string parent=Path.Combine(project,"builds","DV-B1B3-LOCAL-ROUTE","saves");
            string owned=Path.Combine(parent,"tests",Guid.NewGuid().ToString("N"));
            Assert.AreEqual(Path.GetFullPath(owned),
                HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(owned));
            Assert.Throws<ArgumentException>(()=>HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(parent));
            Assert.Throws<ArgumentException>(()=>HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(project));
            Assert.Throws<ArgumentException>(()=>HeadquartersDeliveryRoot.ResolveOwnedSaveRoot(
                Path.Combine(project,"builds","other","saves")));
            Assert.Throws<ArgumentException>(()=>HeadquartersDeliveryRoot.ResolveOwnedSaveRoot("relative"));
        }

        [Test]
        public void DuelFilesAreIsolatedBySyntheticSlotAndReadBackExactly()
        {
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            string owned=Path.Combine(project,"builds","DV-B1B3-LOCAL-ROUTE","saves",
                "post-qa","store-tests",Guid.NewGuid().ToString("N"));
            var a=new LocalChalkDuelSaveStore(owned,"A");
            var b=new LocalChalkDuelSaveStore(owned,"B");
            Assert.IsFalse(a.TryRead(out _));Assert.IsFalse(b.TryRead(out _));
            a.Write("{\"version\":1,\"slot\":\"A\"}");
            b.Write("{\"version\":1,\"slot\":\"B\"}");
            Assert.IsTrue(a.TryRead(out string? first));
            Assert.IsTrue(b.TryRead(out string? second));
            Assert.AreEqual("{\"version\":1,\"slot\":\"A\"}",first);
            Assert.AreEqual("{\"version\":1,\"slot\":\"B\"}",second);
            a.Write("{\"version\":2,\"slot\":\"A\"}");
            Assert.IsTrue(b.TryRead(out second));
            Assert.AreEqual("{\"version\":1,\"slot\":\"B\"}",second);
            Assert.Throws<ArgumentOutOfRangeException>(()=>new LocalChalkDuelSaveStore(owned,"C"));
        }

        [Test]
        public void DuelPayloadRejectsSlotSwapAndUnboundLegacyWithoutDeletingEitherFile()
        {
            string owned=OwnedTestRoot("slot-swap");
            var a=new LocalChalkDuelSaveStore(owned,"A");
            var b=new LocalChalkDuelSaveStore(owned,"B");
            ChalkDuelTrainingHost aHost=ChalkDuelTrainingHost.StartOrRestore(a);
            ChalkDuelTrainingHost.StartOrRestore(b);
            Assert.IsTrue(aHost.SelectCell(0,0).Accepted);
            Assert.IsTrue(aHost.ConfirmSelection().Accepted);
            Assert.IsTrue(a.TryRead(out string? restoredA));
            Assert.IsTrue(b.TryRead(out string? restoredB));
            Assert.AreNotEqual(restoredA,restoredB);
            Assert.AreEqual(SaveLoadStatus.Restored,ChalkDuelSaveCodec.Decode(restoredA).Status);
            Assert.AreEqual(SaveLoadStatus.Restored,ChalkDuelSaveCodec.Decode(restoredB).Status);
            ChalkDuelTrainingHost.StartOrRestore(a);
            ChalkDuelTrainingHost.StartOrRestore(b);
            string aPath=Path.Combine(owned,"chalk-duel-A.json");
            string bPath=Path.Combine(owned,"chalk-duel-B.json");
            File.Copy(aPath,bPath,true);
            byte[] swapped=File.ReadAllBytes(bPath);
            Assert.Throws<InvalidDataException>(()=>b.TryRead(out _));
            Assert.Throws<InvalidDataException>(()=>ChalkDuelTrainingHost.StartOrRestore(b));
            Assert.Throws<InvalidDataException>(()=>b.Delete());
            CollectionAssert.AreEqual(swapped,File.ReadAllBytes(bPath));
            File.WriteAllText(bPath,restoredA!,new UTF8Encoding(false,true));
            byte[] unbound=File.ReadAllBytes(bPath);
            Assert.Throws<InvalidDataException>(()=>b.TryRead(out _));
            CollectionAssert.AreEqual(unbound,File.ReadAllBytes(bPath));
        }

        [Test]
        public void DuelReadChecksByteBoundaryBeforeAllocationAndRejectsMalformedUtf8()
        {
            string owned=OwnedTestRoot("byte-boundary");
            var store=new LocalChalkDuelSaveStore(owned,"A");
            Directory.CreateDirectory(owned);
            string path=Path.Combine(owned,"chalk-duel-A.json");
            using(var exact=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                exact.SetLength(LocalChalkDuelSaveStore.MaximumSaveBytes);
            InvalidDataException boundary=Assert.Throws<InvalidDataException>(()=>store.TryRead(out _))!;
            Assert.That(boundary.Message,Does.Contain("slot binding"));
            using(var over=new FileStream(path,FileMode.Open,FileAccess.Write,FileShare.None))
                over.SetLength(LocalChalkDuelSaveStore.MaximumSaveBytes+1);
            InvalidDataException limit=Assert.Throws<InvalidDataException>(()=>store.TryRead(out _))!;
            Assert.That(limit.Message,Does.Contain("byte limit"));
            File.WriteAllBytes(path,new byte[]{0xFF,0xFE,0xFF});
            Assert.Throws<DecoderFallbackException>(()=>store.TryRead(out _));
        }

        private static string OwnedTestRoot(string name)
        {
            string project=Path.GetFullPath(Path.Combine(Application.dataPath,"..",".."));
            return Path.Combine(project,"builds","DV-B1B3-LOCAL-ROUTE","saves","post-qa",
                name,Guid.NewGuid().ToString("N"));
        }

    }
}
