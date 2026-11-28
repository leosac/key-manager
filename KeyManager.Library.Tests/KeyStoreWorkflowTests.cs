using Leosac.KeyManager.Library.DivInput;
using Leosac.KeyManager.Library.KeyStore;
using Leosac.KeyManager.Library.KeyStore.Memory;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class KeyStoreWorkflowTests
    {
        private static MemoryKeyEntry Entry(string id, string label = "key")
        {
            var entry = new MemoryKeyEntry { Identifier = new KeyEntryId(id) { Label = label } };
            entry.SetVariant("AES128");
            entry.Variant!.KeyContainers[0].Key.SetAggregatedValueAsString("00112233445566778899AABBCCDDEEFF");
            return entry;
        }

        private sealed class CapturingStore : MemoryKeyStore
        {
            public IList<IChangeKeyEntry>? Changes { get; private set; }

            public override Task Store(IList<IChangeKeyEntry> changes)
            {
                Changes = changes.ToList();
                return Task.CompletedTask;
            }
        }

        private sealed class DiversificationCapturingStore : MemoryKeyStore
        {
            public string? DivInput { get; private set; }

            public override Task<string?> ResolveKeyLink(KeyEntryId identifier, KeyEntryClass keClass, string? selector, string? divInput)
            {
                DivInput = divInput;
                return Task.FromResult<string?>("FFEEDDCCBBAA99887766554433221100");
            }

            public override Task<string?> ResolveKeyEntryLink(KeyEntryId identifier, KeyEntryClass keClass, string? divInput, WrappingKey? wrappingKey, KeyEntryId? targetIdentifier)
            {
                DivInput = divInput;
                return Task.FromResult<string?>("test-cryptogram");
            }
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Publish_PassesPaddedDiversificationInputToLinkedStore(bool entryLink)
        {
            var source = new MemoryKeyStore();
            var target = new CapturingStore();
            var linked = new DiversificationCapturingStore();
            var entry = Entry("target");
            Link link = entryLink ? new KeyEntryLink() : entry.Variant!.KeyContainers.Single().Key.Link;
            if (entryLink)
                entry.Link = (KeyEntryLink)link;
            link.KeyStoreFavorite = "favorite";
            link.KeyIdentifier = new KeyEntryId("linked");
            link.DivInput.Add(new StaticDivInputFragment { Input = "AABB" });
            link.DivInput.Add(new PaddingDivInputFragment { PadLength = 4, PadByte = 0x80 });
            await source.Create(entry);

            await source.Publish(target, _ => linked, null, KeyEntryClass.Symmetric, null, null);

            Assert.AreEqual("AABB8080", linked.DivInput);
            Assert.IsNotNull(target.Changes);
            var change = target.Changes.Single();
            if (entryLink)
                Assert.AreEqual("test-cryptogram", ((KeyEntryCryptogram)change).Value);
            else
                Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", ((KeyEntry)change).Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
        }

        [TestMethod]
        public async Task Publish_WithLinkResolutionDisabledPreservesLinkAndResolvesVariables()
        {
            var source = new MemoryKeyStore { Options = new StoreOptions { ResolveKeyLinks = false, PublishVariable = "site" } };
            var target = new MemoryKeyStore();
            var entry = Entry("target");
            var link = entry.Variant!.KeyContainers[0].Key.Link;
            link.KeyStoreFavorite = "source";
            link.KeyIdentifier.Id = "key-%{pubvar}";
            await source.Create(entry);

            await source.Publish(target, null, null, KeyEntryClass.Symmetric, null, null);

            var stored = await target.Get(new KeyEntryId("target"), KeyEntryClass.Symmetric);
            var storedLink = stored!.Variant!.KeyContainers[0].Key.Link;
            Assert.AreEqual("source", storedLink.KeyStoreFavorite);
            Assert.AreEqual("key-site", storedLink.KeyIdentifier.Id);
        }

        [TestMethod]
        public async Task Publish_WhenSecretIsRejectedDoesNotStoreAndCleansSecrets()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "target-secret" } };
            var linked = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "linked-secret" } };
            var entry = Entry("target");
            entry.Variant!.KeyContainers[0].Key.Link.KeyStoreFavorite = "source";
            entry.Variant.KeyContainers[0].Key.Link.KeyIdentifier.Id = "linked";
            await source.Create(entry);

            var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => source.Publish(target, _ => linked, (_, _) => Task.FromResult(false), KeyEntryClass.Symmetric, null, null));

            StringAssert.Contains(error.Message, "Missing secret");
            Assert.AreEqual(0, (await target.GetAll()).Count);
            Assert.AreEqual(string.Empty, target.Properties.Secret);
            Assert.AreEqual(string.Empty, linked.Properties.Secret);
        }

        [TestMethod]
        public async Task Publish_ResolvesLinkedEntryAndCleansSecrets()
        {
            var source = new MemoryKeyStore { Options = new StoreOptions { PublishVariable = "site" } };
            var target = new CapturingStore { Properties = new MemoryKeyStoreProperties { Secret = "target-secret" } };
            var linked = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "linked-secret" } };
            await linked.Create(Entry("key-site", "linked"));
            var entry = Entry("target-%{pubvar}");
            entry.Link = new KeyEntryLink { KeyStoreFavorite = "favorite", KeyIdentifier = new KeyEntryId("key-%{pubvar}"), WrappingKey = new WrappingKey { KeyId = new KeyEntryId(null) } };
            await source.Create(entry);
            string? requestedFavorite = null;

            await source.Publish(target, name => name == "favorite" ? linked : null, (_, favorite) =>
            {
                requestedFavorite = favorite;
                return Task.FromResult(true);
            }, KeyEntryClass.Symmetric, null, null);

            Assert.AreEqual("favorite", requestedFavorite);
            Assert.IsNotNull(target.Changes);
            var change = target.Changes.Single() as KeyEntryCryptogram;
            Assert.IsNotNull(change);
            Assert.AreEqual("target-site", change.Identifier.Id);
            Assert.IsNotNull(change.Value);
            var resolved = Newtonsoft.Json.JsonConvert.DeserializeObject<KeyEntry>(change.Value, KeyEntry.CreateJsonSerializerSettings());
            Assert.AreEqual("key-site", resolved!.Identifier.Id);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", resolved.Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
            Assert.AreEqual(string.Empty, target.Properties.Secret);
            Assert.AreEqual(string.Empty, linked.Properties.Secret);
        }

        [TestMethod]
        public async Task Publish_MultipleClassesStoresAllEntries()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            await source.Create(Entry("one", "one"));
            await source.Create(Entry("two", "two"));
            var callbacks = new List<(KeyEntryClass, int)>();

            await source.Publish(target, null, null,
                new[] { (KeyEntryClass.Symmetric, (IEnumerable<KeyEntryId>?)new[] { new KeyEntryId("one") }), (KeyEntryClass.Asymmetric, (IEnumerable<KeyEntryId>?)null) },
                (_, keyClass, count) => callbacks.Add((keyClass, count)));

            Assert.AreEqual(1, (await target.GetAll()).Count);
            Assert.AreEqual("one", (await target.GetAll()).Single().Id);
            CollectionAssert.AreEqual(new[] { (KeyEntryClass.Symmetric, 1), (KeyEntryClass.Asymmetric, 0) }, callbacks.ToArray());
        }

        [TestMethod]
        public async Task GetKey_SelectsVersionAndReturnsNullForUnknownSelector()
        {
            var store = new MemoryKeyStore();
            var entry = Entry("one");
            entry.Variant!.KeyContainers.Clear();
            entry.Variant.KeyContainers.Add(new KeyVersion("A", 1, new Key(["AES", "Symmetric"], 128, "00112233445566778899AABBCCDDEEFF")));
            entry.Variant.KeyContainers.Add(new KeyVersion("B", 2, new Key(["AES", "Symmetric"], 128, "FFEEDDCCBBAA99887766554433221100")));
            await store.Create(entry);

            Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", await store.GetKeyValue(new KeyEntryId("one"), KeyEntryClass.Symmetric, "2", null));
            Assert.IsNull(await store.GetKey(new KeyEntryId("one"), KeyEntryClass.Symmetric, "3"));
        }

        [TestMethod]
        public async Task Import_TransfersSelectedEntriesFromSource()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            await source.Create(Entry("one", "one"));
            await source.Create(Entry("two", "two"));

            await target.Import(source, _ => null, null,
                new[] { (KeyEntryClass.Symmetric, (IEnumerable<KeyEntryId>?)new[] { new KeyEntryId("two") }) }, null);

            Assert.AreEqual("two", (await target.GetAll()).Single().Id);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", await target.GetKeyValue(new KeyEntryId("two"), KeyEntryClass.Symmetric, null, null));
        }

        [TestMethod]
        public async Task Diff_IdenticalStoresMatch()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            await source.Create(Entry("one", "one"));
            await target.Create(Entry("one", "one"));

            await source.Diff(target, _ => null, null, KeyEntryClass.Symmetric, null, null);

            Assert.AreEqual(1, (await target.GetAll()).Count);
        }

        [TestMethod]
        public async Task ResolveKeyEntryLink_ReturnsSerializedKeyEntry()
        {
            var store = new MemoryKeyStore();
            await store.Create(Entry("one", "one"));
            var result = await store.ResolveKeyEntryLink(new KeyEntryId("one"), KeyEntryClass.Symmetric, null, null, null);
            Assert.IsNotNull(result);
            var entry = Newtonsoft.Json.JsonConvert.DeserializeObject<KeyEntry>(result, KeyEntry.CreateJsonSerializerSettings());
            Assert.AreEqual("one", entry!.Identifier.Id);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", entry.Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
        }

        [TestMethod]
        public async Task ResolveKeyLink_RejectsMissingKey()
        {
            var store = new MemoryKeyStore();
            var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => store.ResolveKeyLink(new KeyEntryId("missing"), KeyEntryClass.Symmetric, null, null));
            StringAssert.Contains(error.Message, "do not exists");
        }

        [TestMethod]
        public async Task Diff_MultipleClassesReportsChangedAndMissingEntries()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "secret" } };
            await source.Create(Entry("one", "one"));
            await source.Create(Entry("two", "two"));
            var changed = Entry("one", "one");
            changed.Variant!.KeyContainers[0].Key.SetAggregatedValueAsString("FFEEDDCCBBAA99887766554433221100");
            await target.Create(changed);
            var callbacks = new List<(KeyEntryClass, int)>();

            var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => source.Diff(target, _ => null, null,
                new[] { (KeyEntryClass.Symmetric, (IEnumerable<KeyEntryId>?)null) },
                (_, keyClass, count) => callbacks.Add((keyClass, count))));

            StringAssert.Contains(error.Message, "Missing: 1 - Differences: 1");
            StringAssert.Contains(error.Message, "doesn't match");
            StringAssert.Contains(error.Message, "is missing");
            CollectionAssert.AreEqual(new[] { (KeyEntryClass.Symmetric, 2) }, callbacks.ToArray());
            Assert.AreEqual(string.Empty, target.Properties.Secret);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Diff_ReportsDifferentVariants(bool multiClass)
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            await source.Create(Entry("one", "one"));
            var other = Entry("one", "one");
            other.SetVariant("AES256");
            await target.Create(other);

            var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => multiClass
                ? source.Diff(target, _ => null, null, new[] { (KeyEntryClass.Symmetric, (IEnumerable<KeyEntryId>?)null) }, null)
                : source.Diff(target, _ => null, null, KeyEntryClass.Symmetric, null, null));

            StringAssert.Contains(error.Message, "Missing: 0 - Differences: 1");
            StringAssert.Contains(error.Message, "Variant of");
        }

        [TestMethod]
        public async Task Publish_AllClassesDryRunDoesNotAlterTarget()
        {
            var source = new MemoryKeyStore { Options = new StoreOptions { DryRun = true } };
            var target = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "secret" } };
            await source.Create(Entry("one", "one"));
            var callbacks = new List<(KeyEntryClass, int)>();

            await source.Publish(target, null, null, (_, keyClass, count) => callbacks.Add((keyClass, count)));

            Assert.AreEqual(0, (await target.GetAll()).Count);
            CollectionAssert.AreEqual(new[] { (KeyEntryClass.Symmetric, 1), (KeyEntryClass.Asymmetric, 0) }, callbacks.ToArray());
            Assert.AreEqual(string.Empty, target.Properties.Secret);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Diff_ReportsDifferentProperties(bool multiClass)
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore();
            await source.Create(Entry("one", "one"));
            var other = Entry("one", "one");
            other.Properties = null;
            await target.Create(other);

            var error = await Assert.ThrowsExactlyAsync<KeyStoreException>(() => multiClass
                ? source.Diff(target, _ => null, null, new[] { (KeyEntryClass.Symmetric, (IEnumerable<KeyEntryId>?)null) }, null)
                : source.Diff(target, _ => null, null, KeyEntryClass.Symmetric, null, null));

            StringAssert.Contains(error.Message, "Missing: 0 - Differences: 1");
            StringAssert.Contains(error.Message, "Properties of");
        }

        [TestMethod]
        public async Task Import_OneClassDryRunLeavesTargetUnchanged()
        {
            var source = new MemoryKeyStore();
            var target = new MemoryKeyStore { Options = new StoreOptions { DryRun = true } };
            await source.Create(Entry("one", "one"));
            var callbacks = new List<(KeyEntryClass, int)>();

            await target.Import(source, _ => null, null, KeyEntryClass.Symmetric, null,
                (_, keyClass, count) => callbacks.Add((keyClass, count)));

            Assert.AreEqual(0, (await target.GetAll()).Count);
            CollectionAssert.AreEqual(new[] { (KeyEntryClass.Symmetric, 1) }, callbacks.ToArray());
        }

        [TestMethod]
        public async Task Import_MultipleClassesDryRunLeavesTargetUnchanged()
        {
            var source = new MemoryKeyStore { Properties = new MemoryKeyStoreProperties { Secret = "secret" } };
            var target = new MemoryKeyStore { Options = new StoreOptions { DryRun = true } };
            await source.Create(Entry("one", "one"));
            var callbacks = new List<(KeyEntryClass, int)>();

            await target.Import(source, _ => null, null,
                new[] { (KeyEntryClass.Symmetric, (IEnumerable<KeyEntryId>?)null), (KeyEntryClass.Asymmetric, (IEnumerable<KeyEntryId>?)null) },
                (_, keyClass, count) => callbacks.Add((keyClass, count)));

            Assert.AreEqual(0, (await target.GetAll()).Count);
            CollectionAssert.AreEqual(new[] { (KeyEntryClass.Symmetric, 1), (KeyEntryClass.Asymmetric, 0) }, callbacks.ToArray());
            Assert.AreEqual(string.Empty, source.Properties.Secret);
        }
    }
}
