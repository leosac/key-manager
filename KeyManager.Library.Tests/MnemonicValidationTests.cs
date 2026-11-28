using Leosac.KeyManager.Library.KeyGen.Mnemonic;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class MnemonicValidationTests
    {
        [TestMethod]
        [DataRow("abandon abandon")]
        [DataRow("abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon notaword")]
        public void MnemonicToEntropy_RejectsInvalidWordsAndCounts(string mnemonic)
        {
            var bip39 = new BIP39();
            Assert.ThrowsExactly<MnemonicException>(() => bip39.MnemonicToEntropy(mnemonic, WordlistLang.English));
        }

        [TestMethod]
        public void MnemonicToEntropy_RejectsInvalidChecksum()
        {
            var bip39 = new BIP39();
            var invalid = string.Join(" ", Enumerable.Repeat("abandon", 12));
            var error = Assert.ThrowsExactly<MnemonicException>(() => bip39.MnemonicToEntropy(invalid, WordlistLang.English));
            StringAssert.Contains(error.Message, "checksum");
        }

        [TestMethod]
        [DataRow(15)]
        [DataRow(17)]
        [DataRow(33)]
        public void EntropyToMnemonic_RejectsInvalidEntropyLengths(int length)
        {
            var bip39 = new BIP39();
            Assert.ThrowsExactly<MnemonicException>(() => bip39.EntropyToMnemonic(Convert.ToHexString(new byte[length]), WordlistLang.English));
        }

        [TestMethod]
        public void GenerateMnemonic_ProducesRecoverableEntropyOfRequestedSize()
        {
            var bip39 = new BIP39();
            var mnemonic = bip39.GenerateMnemonic(128, WordlistLang.English);
            Assert.AreEqual(12, mnemonic.Split(' ').Length);
            Assert.AreEqual(32, bip39.MnemonicToEntropy(mnemonic, WordlistLang.English).Length);
            Assert.ThrowsExactly<MnemonicException>(() => bip39.GenerateMnemonic(129, WordlistLang.English));
        }
    }
}
