using System.Globalization;
using Leosac.KeyManager.Library.DivInput;
using Leosac.KeyManager.Library.KeyStore.Memory;
using Leosac.KeyManager.Library.Policy;
using Leosac.KeyManager.Library.UI;
using Leosac.KeyManager.Library.UI.Domain;
using MaterialDesignThemes.Wpf;

namespace Leosac.KeyManager.Library.KeyStore.NXP_SAM.Tests
{
    [TestClass]
    public class ViewModelBehaviorTests
    {
        [TestMethod]
        [DataRow("", false)]
        [DataRow("  ", false)]
        [DataRow("valid", true)]
        public void RequiredFieldValidation_RejectsWhitespace(string value, bool expected)
        {
            var rule = new NotEmptyValidationRule();
            var result = rule.Validate(value, CultureInfo.InvariantCulture);
            Assert.AreEqual(expected, result.IsValid);
            if (!expected) Assert.AreEqual("Field is required.", result.ErrorContent);
        }

        [TestMethod]
        public void KeyPolicyValidation_ReportsInvalidLength()
        {
            var rule = new KeyPolicyValidationRule { Policy = new KeyLengthPolicy(32) };
            var invalid = rule.Validate("AABB", CultureInfo.InvariantCulture);
            var valid = rule.Validate("AABBCCDD", CultureInfo.InvariantCulture);

            Assert.IsFalse(invalid.IsValid);
            Assert.AreEqual("Wrong key length.", invalid.ErrorContent);
            Assert.IsTrue(valid.IsValid);
        }

        [TestMethod]
        public void BatchOptions_ClampsValuesAndUpdatesStatusAndSummary()
        {
            var options = new PublishBatchOptions();
            Assert.AreEqual("Not supported", options.FlowStatusMessage);
            options.IsSupported = true;
            Assert.AreEqual("Disabled", options.FlowStatusMessage);
            options.IsEnabled = true;
            options.Count = 10000;
            options.TimeoutWait = true;
            options.TimeoutWaitSeconds = 1;
            options.ContinuousMode = false;

            Assert.AreEqual("Enabled", options.FlowStatusMessage);
            Assert.AreEqual(9999, options.Count);
            Assert.AreEqual(5, options.TimeoutWaitSeconds);
            StringAssert.Contains(options.Summary, "9999 unit(s)");
            StringAssert.Contains(options.Summary, "Manual mode");
            StringAssert.Contains(options.Summary, "timeout 5s");
            options.Count = 0;
            options.TimeoutWaitSeconds = 1000;
            Assert.AreEqual(1, options.Count);
            Assert.AreEqual(600, options.TimeoutWaitSeconds);
        }

        [TestMethod]
        public async Task KeyEntrySearch_RequiresFavoriteBeforeLoading()
        {
            var viewModel = new KeyEntrySearchDialogViewModel(null);
            await viewModel.LoadAsync();
            Assert.AreEqual("Select a favorite key store first.", viewModel.Error);
            Assert.AreEqual(0, viewModel.Identifiers.Count);
        }

        [TestMethod]
        public async Task Link_RequiresConfiguredFavoriteAndIdentifier()
        {
            var viewModel = new KeyEntryLinkDialogViewModel();
            await viewModel.RunLink();
            Assert.AreEqual("The Link is not correctly setup.", viewModel.LinkError);
            Assert.IsNull(viewModel.LinkResult);
        }

        [TestMethod]
        public async Task KeyLink_ResolvesSelectedKeyVersionFromMemoryStore()
        {
            var store = new MemoryKeyStore();
            var entry = new MemoryKeyEntry { Identifier = new KeyEntryId("one") };
            entry.SetVariant("AES128");
            entry.Variant!.KeyContainers.Clear();
            entry.Variant.KeyContainers.Add(new KeyVersion("A", 1, new Key(["AES", "Symmetric"], 128, "00112233445566778899AABBCCDDEEFF")));
            entry.Variant.KeyContainers.Add(new KeyVersion("B", 2, new Key(["AES", "Symmetric"], 128, "FFEEDDCCBBAA99887766554433221100")));
            await store.Create(entry);
            var viewModel = new KeyLinkDialogViewModel
            {
                Link = new KeyLink { KeyIdentifier = new KeyEntryId("one"), ContainerSelector = "2" }
            };

            await viewModel.RunLinkImpl(store);

            Assert.AreEqual("FFEEDDCCBBAA99887766554433221100", viewModel.LinkResult);
            viewModel.KeyLink!.KeyIdentifier = new KeyEntryId("missing");
            await Assert.ThrowsExactlyAsync<KeyStoreException>(() => viewModel.RunLinkImpl(store));
        }

        [TestMethod]
        public async Task KeyEntryLink_ResolvesSerializedEntryFromMemoryStore()
        {
            var store = new MemoryKeyStore();
            var entry = new MemoryKeyEntry { Identifier = new KeyEntryId("one") { Label = "Main" } };
            entry.SetVariant("AES128");
            entry.Variant!.KeyContainers.Single().Key.SetAggregatedValueAsString("00112233445566778899AABBCCDDEEFF");
            await store.Create(entry);
            var viewModel = new KeyEntryLinkDialogViewModel
            {
                Link = new KeyEntryLink { KeyIdentifier = new KeyEntryId("one"), WrappingKey = new WrappingKey { KeyId = new KeyEntryId(null) } }
            };

            await viewModel.RunLinkImpl(store);

            Assert.IsNotNull(viewModel.LinkResult);
            var result = Newtonsoft.Json.JsonConvert.DeserializeObject<KeyEntry>(viewModel.LinkResult, KeyEntry.CreateJsonSerializerSettings());
            Assert.AreEqual("one", result!.Identifier.Id);
            Assert.AreEqual("Main", result.Identifier.Label);
            Assert.AreEqual("00112233445566778899AABBCCDDEEFF", result.Variant!.KeyContainers.Single().Key.GetAggregatedValueAsString());
        }

        [STATestMethod]
        public void PaddingControl_AcceptsFullDecimalByteRange()
        {
            var fragment = new PaddingDivInputFragment();
            var control = new PaddingDivInputFragmentControl { Fragment = fragment };
            var grid = (System.Windows.Controls.Grid)control.Content;
            var input = grid.Children.OfType<System.Windows.Controls.TextBox>().Single();
            Assert.AreEqual(3, input.MaxLength);

            input.Text = "255";
            input.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
            Assert.AreEqual((byte)255, fragment.PadByte);
            input.Text = "256";
            input.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)!.UpdateSource();
            Assert.AreEqual((byte)255, fragment.PadByte);
            Assert.IsTrue(System.Windows.Controls.Validation.GetHasError(input));
        }

        [TestMethod]
        public void FragmentQrCode_EncodesToPng()
        {
            var viewModel = new KeyCeremonyFragmentControlViewModel { FragmentValue = "00112233" };
            viewModel.GenerateQrCode();
            Assert.IsNotNull(viewModel.QrCode);
            CollectionAssert.AreEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, viewModel.QrCode.Take(8).ToArray());
        }

        [STATestMethod]
        public void KeyEntriesSelection_FilterAndCommandsRespectVisibleItems()
        {
            _ = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            var viewModel = new KeyEntriesControlViewModel(new SnackbarMessageQueue(), KeyEntryClass.Symmetric);
            var first = new SelectableKeyEntryId { KeyEntryId = new KeyEntryId("one") { Label = "Alpha" } };
            var second = new SelectableKeyEntryId { KeyEntryId = new KeyEntryId("two") { Label = "Beta" } };
            viewModel.Identifiers.Add(first);
            viewModel.Identifiers.Add(second);
            first.Selected = true;
            Assert.AreEqual(2, viewModel.VisibleIdentifiersCount);
            Assert.AreEqual(1, viewModel.SelectedIdentifiersCount);

            viewModel.SearchTerms = "BETA";
            viewModel.SearchCommand.Execute(null);
            Assert.AreEqual(1, viewModel.VisibleIdentifiersCount);
            viewModel.ToggleSelectVisibleCommand.Execute(null);
            Assert.IsTrue(first.Selected);
            Assert.IsTrue(second.Selected);
            Assert.AreEqual(2, viewModel.SelectedIdentifiersCount);

            viewModel.ToggleSelectionCommand.Execute(null);
            Assert.IsFalse(first.Selected);
            Assert.IsFalse(second.Selected);
            Assert.AreEqual(0, viewModel.SelectedIdentifiersCount);
            viewModel.ToggleSelectionCommand.Execute(null);
            Assert.IsFalse(first.Selected);
            Assert.IsTrue(second.Selected);

            viewModel.ShowSelection = false;
            viewModel.ShowSelectionChangedCommand.Execute(null);
            Assert.AreEqual(0, viewModel.SelectedIdentifiersCount);
            viewModel.SearchTerms = "missing";
            viewModel.SearchCommand.Execute(null);
            Assert.AreEqual(0, viewModel.VisibleIdentifiersCount);
        }

        [TestMethod]
        public void FolderBrowser_ListsChildrenAndReportsMissingDirectory()
        {
            var root = Path.Combine(Path.GetTempPath(), $"lkm-folder-{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "child"));
            try
            {
                var viewModel = new FolderBrowserDialogViewModel { SelectedDirectory = new DirectoryInfo(root) };
                Assert.AreEqual("child", viewModel.Directories.Single().Name);
                Assert.IsFalse(viewModel.HasError);
                viewModel.SelectedDirectory = new DirectoryInfo(Path.Combine(root, "missing"));
                Assert.AreEqual(0, viewModel.Directories.Count);
                Assert.IsTrue(viewModel.HasError);
                Assert.IsFalse(string.IsNullOrEmpty(viewModel.IOError));
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
