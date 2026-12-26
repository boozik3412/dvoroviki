using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine.UI;

namespace Dvoroviki.Arenas.ChalkDuel.Tests.Editor
{
    public sealed class ClientAssemblyBoundaryTests
    {
        [Test]
        public void SessionAndPersistenceShareTheRootClientAssembly()
        {
            Type[] types =
            {
                typeof(ChalkDuelTrainingSession),
                typeof(ChalkDuelSaveCodec),
                typeof(PlayerPrefsChalkDuelSaveStore),
                typeof(ChalkDuelTrainingHost),
                typeof(ChalkDuelPersistenceBehaviour)
            };
            foreach (Type type in types)
                Assert.That(type.Assembly.GetName().Name, Is.EqualTo("Dvoroviki.ChalkDuel.Client"), type.FullName);

            string[] references = typeof(ChalkDuelTrainingSession).Assembly.GetReferencedAssemblies()
                .Select(item => item.Name).ToArray();
            Assert.That(references, Does.Contain("ChalkDuel"));
            Assert.That(references, Does.Not.Contain("UnityEditor"));
            Assert.That(typeof(Button).Assembly.GetName().Name, Is.EqualTo("UnityEngine.UI"));
            Assert.That(typeof(ChalkDuelTrainingSession).Assembly.GetTypes()
                .Any(type => type.Namespace != null &&
                    (type.Namespace.IndexOf(".Tests", StringComparison.Ordinal) >= 0 ||
                     type.Namespace.IndexOf(".Editor", StringComparison.Ordinal) >= 0)), Is.False);
        }
    }
}
