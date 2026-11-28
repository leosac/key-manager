using Leosac.KeyManager.Library.Crypto;

namespace Leosac.KeyManager.Library.Tests
{
    [TestClass]
    public class AesCmacTests
    {
        [TestMethod]
        [DataRow("", "BB1D6929E95937287FA37D129B756746")]
        [DataRow("6BC1BEE22E409F96E93D7E117393172A", "070A16B46B4D4144F79BDD9DD04A287C")]
        [DataRow("6BC1BEE22E409F96E93D7E117393172AAE2D8A571E03AC9C9EB76FAC45AF8E5130C81C46A35CE411", "DFA66747DE9AE63030CA32611497C827")]
        [DataRow("6BC1BEE22E409F96E93D7E117393172AAE2D8A571E03AC9C9EB76FAC45AF8E5130C81C46A35CE411E5FBC1191A0A52EFF69F2445DF4F9B17AD2B417BE66C3710", "51F0BEBF7E3B9D92FC49741779363CFE")]
        public void AesCmac_MatchesRfc4493Vectors(string message, string expected)
        {
            var key = Convert.FromHexString("2B7E151628AED2A6ABF7158809CF4F3C");

            var mac = AN10922KeyDiversification.AESCMAC(key, Convert.FromHexString(message));

            Assert.AreEqual(expected, Convert.ToHexString(mac));
        }
    }
}
