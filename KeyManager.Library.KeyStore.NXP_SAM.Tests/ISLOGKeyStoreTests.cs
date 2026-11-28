using System.Security.Cryptography;
using System.Text;
using Leosac.KeyManager.Library.DivInput;
using Leosac.KeyManager.Library.KeyStore.NXP_SAM.ISLOG;

namespace Leosac.KeyManager.Library.KeyStore.NXP_SAM.Tests
{
    [TestClass]
    public class ISLOGKeyStoreTests
    {
        private const string Template = """
            <XMLSAMConfiguration>
              <Keyentrys>
                <item>
                  <key><int>7</int></key>
                  <value><KeyEntryUI><KeyEntryUI KeyType="AES">
                    <KeyEntry>
                      <Key keya="00112233445566778899AABBCCDDEEFF" keyb="FFEEDDCCBBAA99887766554433221100" keyc="11111111111111111111111111111111" />
                      <KeyVersion vera="1" verb="2" verc="3" />
                      <KeyEntryInformation cekno="8" cekv="9" />
                      <DESFire desfireAid0="1" desfireAid1="2" desfireAid2="3" desfirekeyno="4" />
                      <KeyUsageCounter kuc="5" />
                    </KeyEntry>
                    <DumpKeyOption Enable="true" DumpKeyOptionB="true" Type="0" KeySlot="12" KeyVersion="4" Diversification="AABB" />
                    <DumpKeyOption Enable="true" DumpKeyOptionC="true" Type="1" KeyLabel="Source" />
                  </KeyEntryUI></KeyEntryUI></value>
                </item>
              </Keyentrys>
            </XMLSAMConfiguration>
            """;

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task Open_LoadsTemplateAndResolvesVersionsPropertiesAndLinks(bool encrypted)
        {
            var path = Path.Combine(Path.GetTempPath(), $"lkm-islog-{Guid.NewGuid():N}.xml");
            const string secret = "00112233445566778899AABBCCDDEEFF";
            try
            {
                var bytes = Encoding.UTF8.GetBytes(Template);
                if (encrypted)
                {
                    using var aes = Aes.Create();
                    aes.Key = Convert.FromHexString(secret);
                    bytes = aes.EncryptCbc(bytes, new byte[16], PaddingMode.PKCS7);
                }
                await File.WriteAllBytesAsync(path, bytes);
                var store = new ISLOGKeyStore { Properties = new ISLOGKeyStoreProperties { TemplateFile = path, Secret = encrypted ? secret : null } };
                await store.Open();

                Assert.IsTrue(await store.CheckKeyEntryExists(new KeyEntryId("7"), KeyEntryClass.Symmetric));
                Assert.IsFalse(await store.CheckKeyEntryExists(new KeyEntryId("8"), KeyEntryClass.Symmetric));
                var entry = await store.Get(new KeyEntryId("7"), KeyEntryClass.Symmetric) as SAMSymmetricKeyEntry;
                Assert.IsNotNull(entry);
                Assert.AreEqual("AES128", entry.Variant!.Name);
                var versions = entry.Variant.KeyContainers.Cast<KeyVersion>().ToArray();
                CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, versions.Select(v => v.Version).ToArray());
                Assert.AreEqual("00112233445566778899AABBCCDDEEFF", versions[0].Key.GetAggregatedValueAsString());
                Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", versions[1].Key.GetAggregatedValueAsString());
                Assert.AreEqual(Link.StorePlaceholder, versions[1].Key.Link.KeyStoreFavorite);
                Assert.AreEqual("12", versions[1].Key.Link.KeyIdentifier.Id);
                Assert.AreEqual("4", versions[1].Key.Link.ContainerSelector);
                Assert.AreEqual("AABB", ((StaticDivInputFragment)versions[1].Key.Link.DivInput.Single()).Input);
                Assert.AreEqual("Source", versions[2].Key.Link.KeyIdentifier.Label);
                Assert.AreEqual((byte)8, entry.SAMProperties!.ChangeKeyRefId);
                Assert.AreEqual((byte)9, entry.SAMProperties.ChangeKeyRefVersion);
                Assert.AreEqual((byte)5, entry.SAMProperties.KeyUsageCounter);
                CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, entry.SAMProperties.DESFireAID);
                Assert.AreEqual((byte)4, entry.SAMProperties.DESFireKeyNum);
                Assert.AreEqual(1, (await store.GetAll(KeyEntryClass.Symmetric)).Count);

                await store.Close(true);
                Assert.AreEqual(0, (await store.GetAll()).Count);
                if (encrypted) Assert.AreEqual(string.Empty, store.Properties!.Secret);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [TestMethod]
        public async Task Access_RejectsUnsupportedClassesAndInvalidIdentifiers()
        {
            var store = new ISLOGKeyStore();
            await Assert.ThrowsExactlyAsync<Exception>(() => store.GetAll(KeyEntryClass.Asymmetric));
            await Assert.ThrowsExactlyAsync<Exception>(() => store.Get(new KeyEntryId("invalid"), KeyEntryClass.Symmetric));
        }
    }
}
