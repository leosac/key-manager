using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.File;
using Leosac.KeyManager.Library.KeyStore.Memory;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class FileKeyStoreTests
    {
        private string directory = null!;

        [TestInitialize]
        public void Initialize()
        {
            directory = Path.Combine(Path.GetTempPath(), "LkmFileStoreTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [TestCleanup]
        public void Cleanup()
        {
            Directory.Delete(directory, recursive: true);
        }

        private FileKeyStore CreateStore(string? secret = null, bool deepListing = true)
        {
            return new FileKeyStore
            {
                Properties = new FileKeyStoreProperties { Fullpath = directory, Secret = secret, DeepListing = deepListing }
            };
        }

        private static MemoryKeyEntry Entry(string id, string label, string value)
        {
            var entry = new MemoryKeyEntry { Identifier = new KeyEntryId(id) { Label = label } };
            entry.SetVariant("AES128");
            entry.Variant!.KeyContainers[0].Key.SetAggregatedValueAsString(value);
            return entry;
        }

        [TestMethod]
        public async Task Store_EncryptsAndReloadsKeyFromNewStoreInstance()
        {
            const string secret = "00112233445566778899AABBCCDDEEFF";
            const string value = "102132435465768798A9BACBDCEDFE0F";
            var store = CreateStore(secret);
            await store.Open();
            await store.Create(Entry("one", "Entry one", value));
            await store.Close(true);

            var data = await System.IO.File.ReadAllBytesAsync(Path.Combine(directory, "one.Symmetric.leok"));
            Assert.IsFalse(Encoding.UTF8.GetString(data).Contains(value, StringComparison.OrdinalIgnoreCase));
            var reopened = CreateStore(secret);
            await reopened.Open();
            var restored = await reopened.Get(new KeyEntryId("one"), KeyEntryClass.Symmetric);
            Assert.IsNotNull(restored);
            Assert.AreEqual("Entry one", restored.Identifier.Label);
            Assert.AreEqual(value, restored.Variant!.KeyContainers[0].Key.GetAggregatedValueAsString());
            await reopened.Close(true);
        }

        [TestMethod]
        public async Task Store_WrongWrappingKeyCannotReadEntry()
        {
            var store = CreateStore("00112233445566778899AABBCCDDEEFF");
            await store.Create(Entry("one", "Entry one", "102132435465768798A9BACBDCEDFE0F"));
            var wrongKeyStore = CreateStore("FFEEDDCCBBAA99887766554433221100");

            await Assert.ThrowsExactlyAsync<CryptographicException>(() => wrongKeyStore.Get(new KeyEntryId("one"), KeyEntryClass.Symmetric));
        }

        [TestMethod]
        public async Task Create_InvalidWrappingKeyDoesNotCreateFile()
        {
            var store = CreateStore("0011");
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Create(Entry("one", "Entry one", "102132435465768798A9BACBDCEDFE0F")));
            Assert.IsFalse(System.IO.File.Exists(Path.Combine(directory, "one.Symmetric.leok")));
        }

        [TestMethod]
        public async Task Listing_RespectsClassAndDeepListingOption()
        {
            var store = CreateStore();
            await store.Create(Entry("one", "Entry one", "102132435465768798A9BACBDCEDFE0F"));
            await store.Create(new KeyEntryCryptogram { Identifier = new KeyEntryId("two"), Value = "encrypted" });

            var shallow = CreateStore(deepListing: false);
            var ids = await shallow.GetAll(KeyEntryClass.Symmetric);
            CollectionAssert.AreEquivalent(new[] { "one", "two" }, ids.Select(id => id.Id).ToArray());
            Assert.IsTrue(ids.All(id => id.Label == null));
            Assert.AreEqual(0, (await shallow.GetAll(KeyEntryClass.Asymmetric)).Count);

            await store.Delete(new KeyEntryId("two"), KeyEntryClass.Symmetric);
            var detailed = await store.GetAll(KeyEntryClass.Symmetric);
            Assert.AreEqual(1, detailed.Count);
            Assert.AreEqual("Entry one", detailed[0].Label);
        }

        [TestMethod]
        public async Task CreateUpdateAndDelete_EnforceExistenceAndPersistReplacement()
        {
            var store = CreateStore();
            var original = Entry("one", "Original", "102132435465768798A9BACBDCEDFE0F");
            await store.Create(original);
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Create(original));
            await store.Update(Entry("one", "Updated", "FFEEDDCCBBAA99887766554433221100"));
            var restored = await store.Get(new KeyEntryId("one"), KeyEntryClass.Symmetric);
            Assert.AreEqual("Updated", restored!.Identifier.Label);
            Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", restored.Variant!.KeyContainers[0].Key.GetAggregatedValueAsString());

            await store.Delete(new KeyEntryId("one"), KeyEntryClass.Symmetric);
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Get(new KeyEntryId("one"), KeyEntryClass.Symmetric));
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Delete(new KeyEntryId("one"), KeyEntryClass.Symmetric));
            await store.Delete(new KeyEntryId("one"), KeyEntryClass.Symmetric, true);
        }

        [TestMethod]
        public async Task Open_MissingDirectoryThrows()
        {
            var store = CreateStore();
            store.GetFileProperties().Fullpath = Path.Combine(directory, "missing");
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.Open());
        }

        [TestMethod]
        public async Task Archive_ExportsOnlyTopLevelKeyFilesAndRestoresThem()
        {
            var store = CreateStore();
            await store.Create(Entry("one", "Entry one", "102132435465768798A9BACBDCEDFE0F"));
            await System.IO.File.WriteAllTextAsync(Path.Combine(directory, "ignored.txt"), "not a key");
            var archivePath = Path.Combine(directory, "export.zip");

            FileKeyStoreArchive.Export(archivePath, store);
            using (var zip = ZipFile.OpenRead(archivePath))
            {
                CollectionAssert.AreEqual(new[] { "one.Symmetric.leok" }, zip.Entries.Select(e => e.FullName).ToArray());
            }
            await store.Delete(new KeyEntryId("one"), KeyEntryClass.Symmetric);
            FileKeyStoreArchive.Import(archivePath, store);
            var restored = await store.Get(new KeyEntryId("one"), KeyEntryClass.Symmetric);
            Assert.AreEqual("Entry one", restored!.Identifier.Label);
            Assert.AreEqual("102132435465768798A9BACBDCEDFE0F", restored.Variant!.KeyContainers[0].Key.GetAggregatedValueAsString());
        }
    }
}
