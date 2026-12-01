using ArgeusBTC.Core.Bitcoin;

namespace ArgeusBTC.Core.Tests;

public class BitcoinTransactionSerializationTests
{
    private const string GenesisCoinbase =
        "01000000010000000000000000000000000000000000000000000000000000000000000000" +
        "ffffffff4d04ffff001d0104455468652054696d65732030332f4a616e2f3230303920" +
        "4368616e63656c6c6f72206f6e206272696e6b206f66207365636f6e64206261696c" +
        "6f757420666f722062616e6b73ffffffff0100f2052a01000000434104678afdb0" +
        "fe5548271967f1a67130b7105cd6a828e03909a67962e0ea1f61deb649f6bc3f4" +
        "cef38c4f35504e51ec112de5c384df7ba0b8d578a4c702b6bf11d5fac00000000";

    [Fact]
    public void Validates_genesis_coinbase_non_witness_serialization()
    {
        var result = BitcoinTransactionSerialization.Validate(Convert.FromHexString(GenesisCoinbase));

        Assert.True(result.IsValid);
        Assert.Equal(BitcoinTransactionSerializationError.None, result.Error);
        Assert.Equal(1, result.InputCount);
        Assert.Equal(1, result.OutputCount);
    }

    [Fact]
    public void Validates_genesis_coinbase_identity_and_script_size()
    {
        var result = BitcoinTransactionSerialization.ValidateCoinbase(Convert.FromHexString(GenesisCoinbase));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Validates_BIP34_coinbase_height_with_minimal_script_encoding()
    {
        var height227931 = CoinbaseWithScriptSig([0x03, 0x5b, 0x7a, 0x03, 0x00]);
        var height1 = CoinbaseWithScriptSig([0x51, 0x00]);
        var height16 = CoinbaseWithScriptSig([0x60, 0x00]);

        Assert.True(BitcoinTransactionSerialization.ValidateCoinbaseHeight(height227931, 227_931).IsValid);
        Assert.True(BitcoinTransactionSerialization.ValidateCoinbaseHeight(height1, 1).IsValid);
        Assert.True(BitcoinTransactionSerialization.ValidateCoinbaseHeight(height16, 16).IsValid);
    }

    [Theory]
    [InlineData(127u, "017f00")]
    [InlineData(128u, "02800000")]
    [InlineData(255u, "02ff0000")]
    [InlineData(256u, "02000100")]
    [InlineData(0x80000000u, "05000000800000")]
    [InlineData(uint.MaxValue, "05ffffffff0000")]
    public void Validates_minimal_BIP34_script_number_sign_and_size_boundaries(uint height, string scriptHex)
    {
        var transaction = CoinbaseWithScriptSig(Convert.FromHexString(scriptHex));

        Assert.True(BitcoinTransactionSerialization.ValidateCoinbaseHeight(transaction, height).IsValid);
    }

    [Fact]
    public void Rejects_coinbase_height_mismatch_and_nonminimal_encoding()
    {
        var height227931 = CoinbaseWithScriptSig([0x03, 0x5b, 0x7a, 0x03, 0x00]);
        var nonminimalHeight = CoinbaseWithScriptSig([0x04, 0x5b, 0x7a, 0x03, 0x00, 0x00]);
        var nonminimalSmallHeight = CoinbaseWithScriptSig([0x01, 0x01]);

        Assert.Equal(BitcoinTransactionSerializationError.CoinbaseHeightMismatch,
            BitcoinTransactionSerialization.ValidateCoinbaseHeight(height227931, 227_932).Error);
        Assert.Equal(BitcoinTransactionSerializationError.InvalidCoinbaseHeightEncoding,
            BitcoinTransactionSerialization.ValidateCoinbaseHeight(nonminimalHeight, 227_931).Error);
        Assert.Equal(BitcoinTransactionSerializationError.InvalidCoinbaseHeightEncoding,
            BitcoinTransactionSerialization.ValidateCoinbaseHeight(nonminimalSmallHeight, 1).Error);
    }

    [Fact]
    public void Rejects_truncated_BIP34_height_and_does_not_apply_to_genesis()
    {
        var truncatedHeight = CoinbaseWithScriptSig([0x03, 0x5b, 0x00]);
        var validHeight = CoinbaseWithScriptSig([0x03, 0x5b, 0x7a, 0x03, 0x00]);

        Assert.Equal(BitcoinTransactionSerializationError.InvalidCoinbaseHeightEncoding,
            BitcoinTransactionSerialization.ValidateCoinbaseHeight(truncatedHeight, 227_931).Error);
        Assert.Equal(BitcoinTransactionSerializationError.CoinbaseHeightNotApplicable,
            BitcoinTransactionSerialization.ValidateCoinbaseHeight(validHeight, 0).Error);
    }

    [Fact]
    public void Coinbase_requires_exactly_one_null_outpoint()
    {
        var genesis = Convert.FromHexString(GenesisCoinbase);
        var changedHash = genesis.ToArray();
        changedHash[5] = 1;
        var changedIndex = genesis.ToArray();
        changedIndex[37] = 0;
        var input = new string('0', 64) + "ffffffff02abcdffffffff";
        var output = new string('0', 16) + "00";
        var twoInputs = Convert.FromHexString("0100000002" + input + input + "01" + output + "00000000");

        Assert.Equal(BitcoinTransactionSerializationError.NotCoinbase,
            BitcoinTransactionSerialization.ValidateCoinbase(changedHash).Error);
        Assert.Equal(BitcoinTransactionSerializationError.NotCoinbase,
            BitcoinTransactionSerialization.ValidateCoinbase(changedIndex).Error);
        Assert.Equal(BitcoinTransactionSerializationError.NotCoinbase,
            BitcoinTransactionSerialization.ValidateCoinbase(twoInputs).Error);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Coinbase_script_size_must_be_between_two_and_one_hundred_bytes(int length, bool valid)
    {
        var hex = "0100000001" + new string('0', 64) + "ffffffff" + length.ToString("x2") +
            new string('0', length * 2) + "ffffffff01" + new string('0', 16) + "0000000000";
        var result = BitcoinTransactionSerialization.ValidateCoinbase(Convert.FromHexString(hex));

        Assert.Equal(valid, result.IsValid);
        Assert.Equal(valid ? BitcoinTransactionSerializationError.None :
            BitcoinTransactionSerializationError.CoinbaseScriptSizeOutOfRange, result.Error);
    }

    [Fact]
    public void Coinbase_rejects_long_compactsize_script_and_propagates_framing_errors()
    {
        var prefix = "0100000001" + new string('0', 64) + "fffffffffdfd00";
        var suffix = "ffffffff01" + new string('0', 16) + "0000000000";
        var transaction = Convert.FromHexString(prefix + new string('0', 506) + suffix);

        Assert.True(BitcoinTransactionSerialization.Validate(transaction).IsValid);
        Assert.Equal(BitcoinTransactionSerializationError.CoinbaseScriptSizeOutOfRange,
            BitcoinTransactionSerialization.ValidateCoinbase(transaction).Error);
        Assert.Equal(BitcoinTransactionSerializationError.Truncated,
            BitcoinTransactionSerialization.ValidateCoinbase(transaction.AsSpan(0, 3)).Error);
    }

    [Fact]
    public void Rejects_every_truncated_prefix_of_genesis_transaction()
    {
        var transaction = Convert.FromHexString(GenesisCoinbase);
        for (var length = 0; length < transaction.Length; length++)
        {
            Assert.Equal(BitcoinTransactionSerializationError.Truncated,
                BitcoinTransactionSerialization.Validate(transaction.AsSpan(0, length)).Error);
        }
    }

    [Fact]
    public void Rejects_trailing_data_and_empty_inputs_or_outputs()
    {
        var transaction = Convert.FromHexString(GenesisCoinbase);
        Assert.Equal(BitcoinTransactionSerializationError.TrailingBytes,
            BitcoinTransactionSerialization.Validate([.. transaction, 0]).Error);
        Assert.Equal(BitcoinTransactionSerializationError.InputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(Convert.FromHexString("010000000001")).Error);

        var noOutputs = MinimalTransaction();
        noOutputs[46] = 0;
        Assert.Equal(BitcoinTransactionSerializationError.OutputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(noOutputs).Error);
    }

    [Theory]
    [InlineData("fd0100")]
    [InlineData("fe01000000")]
    [InlineData("ff0100000000000000")]
    public void Rejects_noncanonical_compactsize_input_counts(string encodedCount)
    {
        var bytes = Convert.FromHexString("01000000" + encodedCount);
        Assert.Equal(BitcoinTransactionSerializationError.NonCanonicalCompactSize,
            BitcoinTransactionSerialization.Validate(bytes).Error);
    }

    [Fact]
    public void Accepts_canonical_two_byte_script_length_and_enforces_script_limit()
    {
        var prefix = Convert.FromHexString("0100000001" + new string('0', 72) + "fdfd00");
        var suffix = Convert.FromHexString("ffffffff01" + new string('0', 16) + "00" + "00000000");
        var transaction = prefix.Concat(new byte[253]).Concat(suffix).ToArray();

        Assert.True(BitcoinTransactionSerialization.Validate(transaction).IsValid);
        Assert.Equal(BitcoinTransactionSerializationError.ScriptTooLarge,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxScriptBytes: 252)).Error);
    }

    [Fact]
    public void Validates_multiple_inputs_and_outputs_and_bounds_output_scripts()
    {
        var input = new string('0', 72) + "00ffffffff";
        var output = new string('0', 16) + "02abcd";
        var transaction = Convert.FromHexString("0100000002" + input + input + "02" + output + output + "00000000");

        var result = BitcoinTransactionSerialization.Validate(transaction);
        Assert.True(result.IsValid);
        Assert.Equal(2, result.InputCount);
        Assert.Equal(2, result.OutputCount);
        Assert.Equal(BitcoinTransactionSerializationError.OutputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxOutputs: 1)).Error);
        Assert.Equal(BitcoinTransactionSerializationError.ScriptTooLarge,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxScriptBytes: 1)).Error);
    }

    [Fact]
    public void Rejects_noncanonical_output_script_length()
    {
        var input = new string('0', 72) + "00ffffffff";
        var transaction = Convert.FromHexString("0100000001" + input + "01" + new string('0', 16) + "fd0100ab00000000");

        Assert.Equal(BitcoinTransactionSerializationError.NonCanonicalCompactSize,
            BitcoinTransactionSerialization.Validate(transaction).Error);
    }

    [Theory]
    [InlineData("fe00000100")]
    [InlineData("ff0000000001000000")]
    public void Enforces_count_limit_after_decoding_canonical_large_compactsize(string encodedCount)
    {
        var transaction = Convert.FromHexString("01000000" + encodedCount);
        Assert.Equal(BitcoinTransactionSerializationError.InputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxInputs: 100)).Error);
    }

    [Fact]
    public void Rejects_oversized_script_before_reading_or_allocating_its_payload()
    {
        var transaction = Convert.FromHexString("0100000001" + new string('0', 72) + "ffffffffffffffffff");

        Assert.Equal(BitcoinTransactionSerializationError.ScriptTooLarge,
            BitcoinTransactionSerialization.Validate(transaction).Error);
    }

    [Fact]
    public void Enforces_transaction_and_count_limits_before_reading_untrusted_sizes()
    {
        var transaction = Convert.FromHexString(GenesisCoinbase);
        Assert.Equal(BitcoinTransactionSerializationError.TransactionTooLarge,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxTransactionBytes: 203)).Error);
        Assert.True(BitcoinTransactionSerialization.Validate(transaction, new(MaxTransactionBytes: 204)).IsValid);
        Assert.Equal(BitcoinTransactionSerializationError.InputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(Convert.FromHexString("01000000ffffffffffffffffff")).Error);
        Assert.Equal(BitcoinTransactionSerializationError.InputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxInputs: 0)).Error);
        Assert.Equal(BitcoinTransactionSerializationError.OutputCountOutOfRange,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxOutputs: 0)).Error);
    }

    [Fact]
    public void Rejects_invalid_limits()
    {
        var transaction = MinimalTransaction();
        Assert.Equal(BitcoinTransactionSerializationError.InvalidLimits,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxTransactionBytes: 0)).Error);
        Assert.Equal(BitcoinTransactionSerializationError.InvalidLimits,
            BitcoinTransactionSerialization.Validate(transaction, new(MaxScriptBytes: -1)).Error);
    }

    private static byte[] MinimalTransaction() =>
        Convert.FromHexString("0100000001" + new string('0', 72) + "00ffffffff01" + new string('0', 16) + "0000000000");

    private static byte[] CoinbaseWithScriptSig(byte[] script) =>
        Convert.FromHexString(
            "0100000001" + new string('0', 64) + "ffffffff" + script.Length.ToString("x2") +
            Convert.ToHexString(script) + "ffffffff01" + new string('0', 16) + "0000000000");
}
