using Leosac.KeyManager.Library.KeyStore.File;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class FavoriteTests
    {
        [TestMethod]
        public void UnresolvedProperties_RoundTripWithoutLosingPluginData()
        {
            var favorite = new Favorite
            {
                Name = "Unavailable plugin",
                KeyStoreTypeName = "missing.plugin",
                UnresolvedModule = JObject.Parse("{\"Setting\":\"value\",\"Nested\":{\"Number\":42}}")
            };

            var json = JsonConvert.SerializeObject(favorite);
            var restored = JsonConvert.DeserializeObject<Favorite>(json);

            Assert.IsNotNull(restored);
            Assert.IsFalse(restored.IsResolved);
            Assert.AreEqual("missing.plugin", restored.KeyStoreTypeName);
            Assert.AreEqual("value", restored.UnresolvedModule!["Setting"]!.Value<string>());
            Assert.AreEqual(42, restored.UnresolvedModule["Nested"]!["Number"]!.Value<int>());
        }

        [TestMethod]
        public void Equality_UsesIdentifierNameAndProperties()
        {
            var first = new Favorite { Identifier = "1", Name = "Main", Properties = new FileKeyStoreProperties { Fullpath = "path" } };
            var equivalent = new Favorite { Identifier = "1", Name = "Main", Properties = new FileKeyStoreProperties { Fullpath = "path" } };
            var different = new Favorite { Identifier = "1", Name = "Other", Properties = new FileKeyStoreProperties { Fullpath = "path" } };

            Assert.IsTrue(first.IsResolved);
            Assert.IsTrue(first == equivalent);
            Assert.AreEqual(first.GetHashCode(), equivalent.GetHashCode());
            Assert.IsTrue(first != different);
        }
    }
}
