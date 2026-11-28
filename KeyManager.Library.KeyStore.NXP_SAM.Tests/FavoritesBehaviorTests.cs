using Leosac.KeyManager.Library.UI;
using Leosac.KeyManager.Library.KeyStore.Memory;
using Newtonsoft.Json.Linq;

namespace Leosac.KeyManager.Library.KeyStore.NXP_SAM.Tests
{
    [TestClass]
    public class FavoritesBehaviorTests
    {
        [TestMethod]
        public void LoadSafe_SkipsMalformedEntriesAndPreservesMissingPluginData()
        {
            var path = Path.Combine(Path.GetTempPath(), $"lkm-favorites-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, """
                    {"KeyStores":[42,{"Identifier":"id-1","Name":"Main","Properties":{"$type":"Missing.Plugin.Settings, Missing.Plugin","Custom":"keep"}}]}
                    """);
                var favorites = Favorites.LoadSafeFromFile(path);

                Assert.AreEqual(1, favorites.KeyStores.Count);
                var favorite = favorites.Get("MAIN");
                Assert.IsNotNull(favorite);
                Assert.AreSame(favorite, favorites.Get("id-1"));
                Assert.IsFalse(favorite.IsResolved);
                Assert.AreEqual("keep", favorite.UnresolvedModule!["Custom"]!.Value<string>());
                Assert.AreEqual("(Missing module) Settings", favorite.KeyStoreTypeName);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public void CreateFromKeyStore_IndexesAndSetsPublicationAttributes()
        {
            var path = Path.Combine(Path.GetTempPath(), $"lkm-favorites-{Guid.NewGuid():N}.json");
            var favorites = new Favorites(path);
            var store = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties() };

            var favorite = favorites.CreateFromKeyStore(store, save: false);

            Assert.AreSame(favorite, favorites.Get(favorite.Identifier));
            Assert.AreSame(favorite, favorites.Get(favorite.Name.ToUpperInvariant()));
            Assert.AreSame(store.Properties, favorite.Properties);
            Assert.AreEqual(favorite.Name, store.Attributes[KeyStore.ATTRIBUTE_NAME]);
            Assert.AreEqual(Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(favorite.Name)), store.Attributes[KeyStore.ATTRIBUTE_HEXNAME]);
            Assert.IsFalse(File.Exists(path));
        }

        [TestMethod]
        public void ReplaceAll_PersistsNewFavoritesAndRebuildsLookup()
        {
            var path = Path.Combine(Path.GetTempPath(), $"lkm-favorites-{Guid.NewGuid():N}.json");
            try
            {
                var favorites = new Favorites(path);
                favorites.KeyStores.Add(new Favorite { Identifier = "old", Name = "Old" });
                favorites.ReplaceAll([new Favorite { Identifier = "new", Name = "New" }]);

                Assert.IsNull(favorites.Get("old"));
                Assert.AreEqual("new", favorites.Get("NEW")!.Identifier);
                var reloaded = Favorites.LoadSafeFromFile(path);
                Assert.AreEqual("New", reloaded.Get("new")!.Name);
                Assert.AreEqual(1, reloaded.KeyStores.Count);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
