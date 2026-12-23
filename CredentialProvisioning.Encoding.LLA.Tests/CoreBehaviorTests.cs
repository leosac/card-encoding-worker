using System.Text.Json;
using Leosac.CredentialProvisioning.Core.Models;
using Leosac.CredentialProvisioning.Encoding;
using Leosac.CredentialProvisioning.Encoding.Key;

namespace Leosac.CredentialProvisioning.Encoding.LLA.Tests;

[TestClass]
public sealed class CoreBehaviorTests
{
    [TestMethod]
    public void ParameterizedValue_DeserializesNumericAndNumericStringAsInvariantValues()
    {
        var numeric = JsonSerializer.Deserialize<ParameterizedValue<byte>>("17");
        var numericString = JsonSerializer.Deserialize<ParameterizedValue<uint>>("\"429496729\"");

        Assert.AreEqual((byte)17, numeric.Value);
        Assert.AreEqual(429496729u, numericString.Value);
        Assert.IsNull(numeric.ParameterName);
    }

    [TestMethod]
    public void ParameterizedValue_DeserializesAndSerializesPlaceholderWithoutChangingName()
    {
        var value = JsonSerializer.Deserialize<ParameterizedValue<uint>>("\"${FacilityCode}\"");

        Assert.AreEqual("FacilityCode", value.ParameterName);
        Assert.IsNull(value.Value);
        Assert.AreEqual("\"${FacilityCode}\"", JsonSerializer.Serialize(value));
    }

    [TestMethod]
    public void ParameterizedValue_ResolveUsesInvariantConversionAndRejectsAbsentOrInvalidValues()
    {
        var value = new ParameterizedValue<int>("Count");

        Assert.AreEqual(123, value.Resolve(new Dictionary<string, object?> { ["Count"] = "123" }));

        var missing = Assert.ThrowsExactly<EncodingException>(() => value.Resolve(new Dictionary<string, object?>()));
        Assert.AreEqual("Cannot resolve template parameter `Count`.", missing.Message);

        var invalid = Assert.ThrowsExactly<EncodingException>(() => value.Resolve(new Dictionary<string, object?> { ["Count"] = "many" }));
        Assert.AreEqual("Template parameter `Count` has an invalid value for Int32.", invalid.Message);
        Assert.IsInstanceOfType<FormatException>(invalid.InnerException);
    }

    [TestMethod]
    public void ParameterizedValue_ResolveRejectsNullAndOverflowingValues()
    {
        var value = new ParameterizedValue<byte>("FileNumber");

        var nullValue = Assert.ThrowsExactly<EncodingException>(() => value.Resolve(new Dictionary<string, object?> { ["FileNumber"] = null }));
        Assert.AreEqual("Cannot resolve template parameter `FileNumber`.", nullValue.Message);

        var overflow = Assert.ThrowsExactly<EncodingException>(() => value.Resolve(new Dictionary<string, object?> { ["FileNumber"] = 256 }));
        Assert.IsInstanceOfType<OverflowException>(overflow.InnerException);
    }

    [TestMethod]
    public void ParameterizedValue_ResolveReadsJsonElementValues()
    {
        using var numericDocument = JsonDocument.Parse("513");
        using var stringDocument = JsonDocument.Parse("\"514\"");
        var value = new ParameterizedValue<uint>("CardNumber");

        Assert.AreEqual(513u, value.Resolve(new Dictionary<string, object?> { ["CardNumber"] = numericDocument.RootElement }));
        Assert.AreEqual(514u, value.Resolve(new Dictionary<string, object?> { ["CardNumber"] = stringDocument.RootElement }));
    }

    [TestMethod]
    public void ParameterizedValue_UnsetValueBehavesAsTheTypeDefault()
    {
        var unset = default(ParameterizedValue<byte>);

        Assert.AreEqual((byte)0, unset.Resolve(new Dictionary<string, object?>()));
        Assert.AreEqual((byte)0, (byte)unset);
        Assert.AreEqual("0", JsonSerializer.Serialize(unset));
    }

    [TestMethod]
    public void ParameterizedValue_InvalidJsonLiteralRaisesJsonException()
    {
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<ParameterizedValue<byte>>("300"));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<ParameterizedValue<uint>>("\"F51230\""));
        Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<ParameterizedValue<uint>>("-1"));
    }

    [TestMethod]
    public void ParameterizedValue_ImplicitConversionRequiresAnAlreadyResolvedLiteral()
    {
        ParameterizedValue<int> literal = 29;
        ParameterizedValue<int> parameter = new("Number");

        int literalValue = literal;
        Assert.AreEqual(29, literalValue);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = (int)parameter);
    }

    [TestMethod]
    public void EncodingContext_ResolvesJsonParametersAndMatchesNamesOrdinally()
    {
        var context = new EncodingContext
        {
            Parameters =
            [
                JsonSerializer.Deserialize<CredentialFragmentTemplateParameter>("{\"Name\":\"CardNumber\",\"Value\":\"513\"}")!
            ]
        };

        Assert.AreEqual(513u, context.Resolve(new ParameterizedValue<uint>("CardNumber")));
        Assert.ThrowsExactly<EncodingException>(() => context.Resolve(new ParameterizedValue<uint>("cardnumber")));
    }

    [TestMethod]
    public void EncodingContext_ResolvesLiteralWithoutTemplateParameters()
    {
        var context = new EncodingContext();

        Assert.AreEqual((byte)9, context.Resolve(new ParameterizedValue<byte>(9)));
    }

    [TestMethod]
    public void EncodingService_AppendAndPrependPreserveTheConfiguredByteOrder()
    {
        var appendedContext = new TestCardContext { Buffer = [0x10, 0x20] };
        new TestBufferService(EncodingServiceBufferBehavior.Append).Apply(appendedContext, [0x30, 0x40]);

        var prependedContext = new TestCardContext { Buffer = [0x10, 0x20] };
        new TestBufferService(EncodingServiceBufferBehavior.Prepend).Apply(prependedContext, [0x30, 0x40]);

        CollectionAssert.AreEqual(new byte[] { 0x10, 0x20, 0x30, 0x40 }, appendedContext.Buffer);
        CollectionAssert.AreEqual(new byte[] { 0x30, 0x40, 0x10, 0x20 }, prependedContext.Buffer);
    }

    [TestMethod]
    public void EncodingService_DoNothingAndNullAppendLeaveAnExistingBufferUntouched()
    {
        var original = new byte[] { 0xA1, 0xB2 };
        var doNothingContext = new TestCardContext { Buffer = original };
        var nullAppendContext = new TestCardContext { Buffer = original.ToArray() };

        new TestBufferService(EncodingServiceBufferBehavior.DoNothing).Apply(doNothingContext, [0xFF]);
        new TestBufferService(EncodingServiceBufferBehavior.Append).Apply(nullAppendContext, null);

        CollectionAssert.AreEqual(new byte[] { 0xA1, 0xB2 }, doNothingContext.Buffer);
        CollectionAssert.AreEqual(new byte[] { 0xA1, 0xB2 }, nullAppendContext.Buffer);
        // DoNothing must keep the very same buffer instance, not a copy
        Assert.AreSame(original, doNothingContext.Buffer);
    }

    [TestMethod]
    public void EncodingService_OverwriteReplacesTheBufferIncludingWithNull()
    {
        var context = new TestCardContext { Buffer = [0x01, 0x02] };
        var service = new TestBufferService(EncodingServiceBufferBehavior.Overwrite);

        service.Apply(context, [0x03]);
        CollectionAssert.AreEqual(new byte[] { 0x03 }, context.Buffer);

        service.Apply(context, null);
        Assert.IsNull(context.Buffer);
    }

    [TestMethod]
    public void KeyProvider_AddReplacesAnExistingKeyWithTheSameIdentifier()
    {
        var provider = new KeyProvider();
        var id = Guid.Parse("d13d5262-66c1-4e4f-9f2b-6e0d63f69ef1");
        var first = new CredentialKey { Id = id };
        var replacement = new CredentialKey { Id = id };

        provider.Add(first);
        provider.Add(replacement);

        Assert.AreSame(replacement, provider.Get(id));
        Assert.AreEqual(1, provider.Items.Count);
    }

    [TestMethod]
    public void NdefRecord_GetAllTypesReturnsConcreteRecordTypes()
    {
        var types = Leosac.CredentialProvisioning.Encoding.Services.Ndef.NdefRecord.GetAllTypes().ToArray();

        CollectionAssert.AreEquivalent(
            new[]
            {
                typeof(Leosac.CredentialProvisioning.Encoding.Services.Ndef.MimeMediaRecord),
                typeof(Leosac.CredentialProvisioning.Encoding.Services.Ndef.TextRecord),
                typeof(Leosac.CredentialProvisioning.Encoding.Services.Ndef.UriRecord)
            },
            types);
    }

    [TestMethod]
    public void AccessControlFormat_GetAllTypesReturnsConcreteFormats()
    {
        var types = Leosac.CredentialProvisioning.Encoding.Services.AccessControl.AccessControlFormat.GetAllTypes().ToArray();

        Assert.IsTrue(types.Contains(typeof(Leosac.CredentialProvisioning.Encoding.Services.AccessControl.Formats.Wiegand26)));
        Assert.IsTrue(types.All(type => !type.IsAbstract));
    }

    [TestMethod]
    public void KeyProvider_KeyReferencePrefersVolatileKeyThenFallsBackToStoredKey()
    {
        var provider = new KeyProvider();
        var id = Guid.Parse("95e2fbca-6a25-4afe-a31e-6a39c17b2bf0");
        var stored = new CredentialKey { Id = id };
        var volatileKey = new CredentialKey { Id = id };
        var reference = new KeyReference { KeyId = id.ToString() };
        provider.Add(stored);

        Assert.AreSame(volatileKey, provider.Get(reference, [volatileKey]));
        Assert.AreSame(stored, provider.Get(reference));
        Assert.IsNull(provider.Get(new KeyReference { KeyId = "not-a-guid" }));
        Assert.IsNull(provider.Get((KeyReference?)null));
    }

    private sealed class TestBufferService(EncodingServiceBufferBehavior behavior)
        : EncodingService<TestBufferServiceProperties>(new TestBufferServiceProperties { BufferBehavior = behavior })
    {
        public void Apply(CardContext context, byte[]? data) => HandleBuffer(context, data);

        public override void Run(CardContext cardCtx, KeyProvider? keystore, CredentialFragmentTemplateParameter[]? parameters, EncodingAction currentAction)
        {
            throw new NotSupportedException("Run is not needed to exercise buffer handling.");
        }
    }

    private sealed class TestBufferServiceProperties : EncodingServiceProperties;

    private sealed class TestCardContext() : CardContext(null!);

    [TestMethod]
    public void KeyProvider_Snapshot_IsNotChangedByLaterKeyUpdates()
    {
        var kept = Guid.NewGuid();
        var removed = Guid.NewGuid();
        var keys = new KeyProvider();
        keys.Add(new CredentialKey { Id = kept, KeyType = "AES128", KeyStoreType = "database", Value = "00112233445566778899AABBCCDDEEFF" });
        keys.Add(new CredentialKey { Id = removed, KeyType = "AES128", KeyStoreType = "database", Value = "FFEEDDCCBBAA99887766554433221100" });

        var snapshot = keys.Snapshot();
        keys.Add(new CredentialKey { Id = kept, KeyType = "AES128", KeyStoreType = "database", Value = "0102030405060708090A0B0C0D0E0F10" });
        keys.Remove(removed);
        keys.Add(new CredentialKey { Id = Guid.NewGuid(), KeyType = "AES128", KeyStoreType = "database", Value = "00000000000000000000000000000001" });

        Assert.AreEqual("00112233445566778899AABBCCDDEEFF", snapshot.Get(kept)!.Value, "A key replaced later keeps its value for the running process");
        Assert.IsNotNull(snapshot.Get(removed), "A key removed later stays for the running process");
        Assert.AreEqual(2, snapshot.Items.Count);
        Assert.AreEqual("0102030405060708090A0B0C0D0E0F10", keys.Get(kept)!.Value, "The next process gets the new value");
        Assert.IsNull(keys.Get(removed));
    }
}
