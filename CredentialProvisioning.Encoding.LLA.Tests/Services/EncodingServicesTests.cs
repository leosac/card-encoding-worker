using System.Dynamic;
using System.Text.Json;
using Leosac.CredentialProvisioning.Core.Models;
using Leosac.CredentialProvisioning.Encoding.Key;
using Leosac.CredentialProvisioning.Encoding.Services.AccessControl;
using Leosac.CredentialProvisioning.Encoding.Services.AccessControl.Fields;
using Leosac.CredentialProvisioning.Encoding.Services.AccessControl.Formats;

namespace Leosac.CredentialProvisioning.Encoding.LLA.Tests.Services
{
    [TestClass]
    public sealed class EncodingServicesTests
    {
        private static LLACardContext CreateCardContext(IDictionary<string, object?> fields)
        {
            var data = new ExpandoObject();
            var dict = (IDictionary<string, object?>)data;
            foreach (var field in fields)
            {
                dict[field.Key] = field.Value;
            }
            return new LLACardContext(new LLADeviceContext(), new WorkerCredentialBase { Data = data });
        }

        private static EncodingAction CreateDummyAction(out Encoding.Chip.DESFire.SelectApplication properties)
        {
            properties = new Encoding.Chip.DESFire.SelectApplication();
            return new LLA.Chip.DESFire.SelectApplication(properties);
        }

        private static byte[]? PrepareAccessControl(AccessControlFormat format, IDictionary<string, object?> fields)
        {
            var cardCtx = CreateCardContext(fields);
            var service = new LLA.Services.PrepareAccessControlDataService(new Encoding.Services.PrepareAccessControlDataService { FormatDefinition = format });
            service.Run(cardCtx, null, null, CreateDummyAction(out _));
            return cardCtx.Buffer;
        }

        [TestMethod]
        public void PrepareAccessControl_AcceptsTheLargestValueForTheFieldLength()
        {
            var data = PrepareAccessControl(new Binary32(), new Dictionary<string, object?> { ["Uid"] = uint.MaxValue.ToString() });

            CollectionAssert.AreEqual(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, data);
        }

        [TestMethod]
        public void PrepareAccessControl_RejectsAValueOneBitTooLarge()
        {
            var ex = Assert.ThrowsExactly<EncodingException>(() => PrepareAccessControl(new Binary32(), new Dictionary<string, object?> { ["Uid"] = (1UL << 32).ToString() }));

            StringAssert.Contains(ex.Message, "Uid");
        }

        [TestMethod]
        public void Parity_BitsAreDeserializedFromJson()
        {
            var parity = JsonSerializer.Deserialize<Parity>("{\"Bits\":[1,2,3,4]}");

            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, parity?.Bits);
        }

        [TestMethod]
        public void PrepareAccessControl_CustomFormatParityIsComputedOverTheConfiguredBits()
        {
            // 5-bit format: even parity bit at position 0 over the 4-bit number at positions 1-4
            static Custom CreateFormat() => new()
            {
                Name = "Parity test",
                Fields =
                [
                    new Parity { Name = "P", ParityType = ParityType.Even, Bits = [1, 2, 3, 4] },
                    new Number { Name = "Uid", Length = 4, DataType = FieldDataType.Binary, DataRepresentation = FieldDataRepresentation.BigEndian, IsIdentifier = true }
                ]
            };

            // 0111: three bits set, the even parity bit must be set
            var odd = PrepareAccessControl(CreateFormat(), new Dictionary<string, object?> { ["Uid"] = "7" });
            // 0011: two bits set, the even parity bit must be cleared
            var even = PrepareAccessControl(CreateFormat(), new Dictionary<string, object?> { ["Uid"] = "3" });

            CollectionAssert.AreEqual(new byte[] { 0b1011_1000 }, odd);
            CollectionAssert.AreEqual(new byte[] { 0b0001_1000 }, even);
        }

        [TestMethod]
        public void PrepareBiometric_RejectsACardIdLongerThanTheField()
        {
            var cardCtx = CreateCardContext(new Dictionary<string, object?> { ["Uid"] = new string('1', 25), ["Username"] = "User", ["BioData_0"] = new byte[] { 0x01 } });
            var service = new LLA.Services.PrepareBiometricDataService(new Encoding.Services.PrepareBiometricDataService { Product = Encoding.Services.PrepareBiometricDataService.BiometricProduct.MorphoAccess });

            Assert.ThrowsExactly<EncodingException>(() => service.Run(cardCtx, null, null, CreateDummyAction(out _)));
        }

        [TestMethod]
        public void PrepareBiometric_TruncatesALongUserName()
        {
            var cardCtx = CreateCardContext(new Dictionary<string, object?> { ["Uid"] = "123", ["Username"] = "Jean-Christophe Dupont-Durand", ["BioData_0"] = new byte[] { 0x01 } });
            var service = new LLA.Services.PrepareBiometricDataService(new Encoding.Services.PrepareBiometricDataService { Product = Encoding.Services.PrepareBiometricDataService.BiometricProduct.MorphoAccess });

            service.Run(cardCtx, null, null, CreateDummyAction(out _));

            Assert.IsNotNull(cardCtx.Buffer);
            var buffer = System.Text.Encoding.ASCII.GetString(cardCtx.Buffer);
            StringAssert.Contains(buffer, "Jean-Christophe Dupo");
            Assert.IsFalse(buffer.Contains("Dupont"));
        }

        [TestMethod]
        public void CryptoSign_AesCmacWithoutIvUsesAZeroIv()
        {
            // RFC 4493 test vector, example 2 (16-byte message)
            var keyId = Guid.NewGuid();
            var keystore = new KeyProvider();
            keystore.Add(new CredentialKey { Id = keyId, KeyType = "aes128", Value = "2b7e151628aed2a6abf7158809cf4f3c" });
            var cardCtx = CreateCardContext(new Dictionary<string, object?>());
            cardCtx.Buffer = Convert.FromHexString("6bc1bee22e409f96e93d7e117393172a");
            var properties = new Encoding.Services.CryptoDataService { Key = new KeyReference { KeyId = keyId.ToString() }, BufferBehavior = EncodingServiceBufferBehavior.Overwrite };
            properties.Crypto.Operation = CryptoOperation.Sign;
            var service = new LLA.Services.CryptoDataService(properties);

            service.Run(cardCtx, keystore, null, CreateDummyAction(out _));

            // The service keeps the first 8 bytes of 070a16b46b4d4144f79bdd9dd04a287c
            CollectionAssert.AreEqual(Convert.FromHexString("070a16b46b4d4144"), cardCtx.Buffer);
        }

        [TestMethod]
        public void CryptoSign_AesCmacRejectsAnIvLongerThan16Bytes()
        {
            var keyId = Guid.NewGuid();
            var keystore = new KeyProvider();
            keystore.Add(new CredentialKey { Id = keyId, KeyType = "aes128", Value = "2b7e151628aed2a6abf7158809cf4f3c" });
            var cardCtx = CreateCardContext(new Dictionary<string, object?> { ["IV"] = new byte[17] });
            cardCtx.Buffer = [0x01];
            var properties = new Encoding.Services.CryptoDataService { Key = new KeyReference { KeyId = keyId.ToString() }, InitializationVectorField = "IV" };
            properties.Crypto.Operation = CryptoOperation.Sign;
            var service = new LLA.Services.CryptoDataService(properties);

            Assert.ThrowsExactly<EncodingException>(() => service.Run(cardCtx, keystore, null, CreateDummyAction(out _)));
        }

        private static Encoding.Chip.DESFire.SelectApplication ChangeAid(object? sourceValue)
        {
            var cardCtx = CreateCardContext(new Dictionary<string, object?> { ["aid"] = sourceValue });
            var action = CreateDummyAction(out var properties);
            var service = new LLA.Services.ChangeActionPropertyService(new Encoding.Services.ChangeActionPropertyService { PropertyName = "AID", SourceField = "aid" });
            service.Run(cardCtx, null, null, action);
            return properties;
        }

        [TestMethod]
        public void ChangeActionProperty_SetsAParameterizedAidFromDecimalOrHex()
        {
            Assert.AreEqual(123456u, ChangeAid("123456").AID.Value);
            Assert.AreEqual(0xF51230u, ChangeAid("0xF51230").AID.Value);
        }

        [TestMethod]
        public void ChangeActionProperty_RejectsInvalidOrMissingValuesInsteadOfWritingZero()
        {
            Assert.ThrowsExactly<EncodingException>(() => ChangeAid("not a number"));
            Assert.ThrowsExactly<EncodingException>(() => ChangeAid(null));
            Assert.ThrowsExactly<EncodingException>(() => ChangeAid("-1"));
        }

        [TestMethod]
        public void ChangeActionProperty_SetsATemplateParameterValue()
        {
            var cardCtx = CreateCardContext(new Dictionary<string, object?>());
            var action = CreateDummyAction(out var properties);
            var service = new LLA.Services.ChangeActionPropertyService(new Encoding.Services.ChangeActionPropertyService { PropertyName = "AID", SourceProperty = "appAid" });

            service.Run(cardCtx, null, [new CredentialFragmentTemplateParameter { Name = "appAid", Value = "42" }], action);

            Assert.AreEqual(42u, properties.AID.Value);
        }
    }
}
