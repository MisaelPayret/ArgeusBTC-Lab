using ArgeusBTC.Core.Economics;
using ArgeusBTC.Core.Formatting;
using ArgeusBTC.Core.Pool;
using ArgeusBTC.Core.Safety;
using ArgeusBTC.Core.Wallet;

namespace ArgeusBTC.Core.Tests;

public class HashrateFormatterTests
{
    [Theory]
    [InlineData(0, "0 H/s")]
    [InlineData(999, "999 H/s")]
    [InlineData(999_995, "1.00 MH/s")]
    [InlineData(1.5e12, "1.50 TH/s")]
    [InlineData(-1, "— H/s")]
    [InlineData(double.NaN, "— H/s")]
    public void Format_handles_boundaries_and_invalid_input(double value, string expected) =>
        Assert.Equal(expected, HashrateFormatter.Format(value));

    [Fact]
    public void LogProgress_is_half_way_at_one_megahash() =>
        Assert.Equal(0.5, HashrateFormatter.LogProgressToTarget(1e6), 6);

    [Fact]
    public void GapFactor_is_null_without_measurement_and_floors_at_one()
    {
        Assert.Null(HashrateFormatter.GapFactor(0));
        Assert.Equal(1e4, HashrateFormatter.GapFactor(1e8));
        Assert.Equal(1, HashrateFormatter.GapFactor(5e12));
    }
}

public class SafetyGateTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private static SafetySnapshot AllPass(TemperatureReading? reading = null, ThermalPolicy? policy = null) =>
        new(true, true, true, reading ?? new TemperatureReading(55, Now.AddSeconds(-1), "test"), true, policy ?? new ThermalPolicy(), Now);

    private static GateStatus Sensor(SafetySnapshot s) =>
        SafetyGateEvaluator.Evaluate(s).Single(g => g.Id == "sensor").Status;

    [Fact]
    public void All_gates_passing_allows_start() =>
        Assert.True(SafetyGateEvaluator.CanStart(SafetyGateEvaluator.Evaluate(AllPass())));

    [Fact]
    public void Empty_or_incomplete_gate_sets_block_start()
    {
        var gates = SafetyGateEvaluator.Evaluate(AllPass());

        Assert.False(SafetyGateEvaluator.CanStart([]));
        Assert.False(SafetyGateEvaluator.CanStart([gates[0]]));
        Assert.False(SafetyGateEvaluator.CanStart(gates.Append(gates[0])));
    }

    [Fact]
    public void Missing_sensor_is_unknown_and_blocks_start()
    {
        var s = AllPass() with { CpuTemperature = null };
        Assert.Equal(GateStatus.Unknown, Sensor(s));
        Assert.False(SafetyGateEvaluator.CanStart(SafetyGateEvaluator.Evaluate(s)));
    }

    [Theory]
    [InlineData(55, -6)]   // stale
    [InlineData(55, 2)]    // future timestamp
    [InlineData(150, -1)]  // implausible
    [InlineData(80, -1)]   // at pause threshold
    public void Bad_readings_fail(double celsius, int ageOffsetSeconds) =>
        Assert.Equal(GateStatus.Fail, Sensor(AllPass(new TemperatureReading(celsius, Now.AddSeconds(ageOffsetSeconds), "test"))));

    [Fact]
    public void Incoherent_policy_blocks_start()
    {
        var s = AllPass(policy: new ThermalPolicy(ReduceCelsius: 85, PauseCelsius: 80));
        Assert.False(SafetyGateEvaluator.CanStart(SafetyGateEvaluator.Evaluate(s)));
    }

    [Fact]
    public void Non_finite_or_negative_thermal_thresholds_block_start()
    {
        var invalidPolicies = new[]
        {
            new ThermalPolicy(TargetCelsius: double.NaN),
            new ThermalPolicy(ReduceCelsius: double.PositiveInfinity),
            new ThermalPolicy(PauseCelsius: double.NegativeInfinity),
            new ThermalPolicy(ResumeBelowCelsius: double.NaN),
            new ThermalPolicy(TargetCelsius: -1),
            new ThermalPolicy(ResumeBelowCelsius: -1),
        };

        Assert.All(invalidPolicies, policy =>
            Assert.False(SafetyGateEvaluator.CanStart(SafetyGateEvaluator.Evaluate(AllPass(policy: policy)))));
    }

    [Fact]
    public void Unknown_power_blocks_start() =>
        Assert.False(SafetyGateEvaluator.CanStart(SafetyGateEvaluator.Evaluate(AllPass() with { OnAcPower = null })));
}

public class ThermalSafetyControllerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Requests_work_reduction_and_pause_at_configured_thresholds()
    {
        var controller = new ThermalSafetyController();

        Assert.Equal(ThermalAction.Continue, Evaluate(controller, 69, Now));
        Assert.Equal(ThermalAction.ReduceWork, Evaluate(controller, 70, Now.AddSeconds(1)));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 80, Now.AddSeconds(2)));
    }

    [Fact]
    public void Resumes_only_after_continuous_cool_hold_and_requests_reduced_work()
    {
        var timeProvider = new TestTimeProvider();
        var controller = new ThermalSafetyController(timeProvider);
        var policy = new ThermalPolicy(ResumeHoldSeconds: 60, StaleAfterSeconds: 120);

        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 80, Now, policy));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 64, Now.AddSeconds(1), policy));
        timeProvider.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 64, Now.AddSeconds(60), policy));
        timeProvider.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(ThermalAction.ResumeAtReducedWork, Evaluate(controller, 64, Now.AddSeconds(61), policy));
    }

    [Fact]
    public void Warming_above_resume_threshold_restarts_the_cool_hold()
    {
        var timeProvider = new TestTimeProvider();
        var controller = new ThermalSafetyController(timeProvider);
        var policy = new ThermalPolicy(ResumeHoldSeconds: 60, StaleAfterSeconds: 120);

        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 80, Now, policy));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 64, Now.AddSeconds(1), policy));
        timeProvider.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 66, Now.AddSeconds(31), policy));
        timeProvider.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 64, Now.AddSeconds(32), policy));
        timeProvider.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 64, Now.AddSeconds(91), policy));
        timeProvider.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(ThermalAction.ResumeAtReducedWork, Evaluate(controller, 64, Now.AddSeconds(92), policy));
    }

    [Fact]
    public void Missing_or_stale_sensor_and_withdrawn_consent_latch_stop()
    {
        var controller = new ThermalSafetyController();
        var policy = new ThermalPolicy(ResumeHoldSeconds: 1);

        Assert.Equal(ThermalAction.Pause, Evaluate(controller, 80, Now, policy));
        Assert.Equal(ThermalAction.Stop, controller.Evaluate(null, policy, Now, userConsent: true));
        Assert.Equal(ThermalAction.Stop, Evaluate(controller, 64, Now.AddSeconds(1), policy));
        var staleController = new ThermalSafetyController();
        Assert.Equal(ThermalAction.Stop,
            staleController.Evaluate(Reading(64, Now), policy, Now.AddSeconds(6), userConsent: true));
        var consentController = new ThermalSafetyController();
        Assert.Equal(ThermalAction.Stop,
            consentController.Evaluate(Reading(64, Now.AddSeconds(6)), policy, Now.AddSeconds(6), userConsent: false));
    }

    private static ThermalAction Evaluate(
        ThermalSafetyController controller,
        double celsius,
        DateTimeOffset now,
        ThermalPolicy? policy = null) =>
        controller.Evaluate(Reading(celsius, now), policy ?? new ThermalPolicy(), now, userConsent: true);

    private static TemperatureReading Reading(double celsius, DateTimeOffset timestamp) =>
        new(celsius, timestamp, "test");

    private sealed class TestTimeProvider : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _timestamp;

        public void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
    }
}

public class PoolSettingsValidatorTests
{
    [Theory]
    [InlineData("stratum+tcp://pool.example.com:3333", "pool.example.com", 3333, false)]
    [InlineData("stratum+ssl://pool.example.com:443", "pool.example.com", 443, true)]
    public void Valid_urls_parse(string url, string host, int port, bool tls)
    {
        Assert.True(PoolSettingsValidator.TryParseEndpoint(url, out var ep, out _));
        Assert.Equal(new PoolEndpoint(host, port, tls), ep);
    }

    [Theory]
    [InlineData("stratum+tcp://pool.example.com")]
    [InlineData("http://pool.example.com:3333")]
    [InlineData("stratum+tcp://pool.example.com:3333/path")]
    [InlineData("stratum+tcp://user:pw@pool.example.com:3333")]
    [InlineData("")]
    public void Invalid_urls_are_rejected(string url) =>
        Assert.False(PoolSettingsValidator.TryParseEndpoint(url, out _, out _));

    [Fact]
    public void Worker_with_whitespace_is_rejected() =>
        Assert.NotEmpty(PoolSettingsValidator.Validate(new PoolSettings("stratum+tcp://pool.example.com:3333", "bc1q worker", "x"), out _));

    [Fact]
    public void Valid_settings_have_no_errors() =>
        Assert.Empty(PoolSettingsValidator.Validate(new PoolSettings("stratum+tcp://pool.example.com:3333", "bc1qexample.lab", "x"), out _));
}

public class BitcoinEconomicsTests
{
    private static EconomicsResult Estimate(double hps) =>
        BitcoinEconomics.Estimate(new EconomicsInput(hps, 134823837323273, 3.125, 60179.24, 15, 0.10, 30));

    [Fact]
    public void One_gigahash_for_thirty_days_yields_about_1_4_sats() =>
        Assert.Equal(1.398809, Estimate(1e9).ExpectedSatoshis, 4);

    [Fact]
    public void Break_even_at_15_watts_is_about_1_28_terahash() =>
        Assert.Equal(1.283, Estimate(1e9).BreakEvenHashesPerSecond / 1e12, 3);

    [Fact]
    public void Zero_hashrate_has_infinite_time_per_block() =>
        Assert.True(double.IsPositiveInfinity(Estimate(0).ExpectedYearsPerBlock));

    [Fact]
    public void Non_positive_difficulty_throws() =>
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BitcoinEconomics.Estimate(new EconomicsInput(1, 0, 3.125, 1, 1, 1, 1)));
}

public class UteTariffsTests
{
    [Fact]
    public void Residential_simple_charges_the_tiers_the_extra_kwh_falls_into()
    {
        Assert.Equal(6.744, UteTariffs.Quote(UteTariffKind.ResidencialSimple, MiningSchedule.AllDay, 15, 0, false).UyuPerKwh, 6);

        // 15 W ≈ 10.96 kWh/month on top of 590 kWh: 10 kWh at 8.452, the rest at 10.539.
        var q = UteTariffs.Quote(UteTariffKind.ResidencialSimple, MiningSchedule.AllDay, 15, 590, false);
        Assert.Equal((10 * 8.452 + (q.MonthlyKwh - 10) * 10.539) / q.MonthlyKwh, q.UyuPerKwh, 6);
    }

    [Fact]
    public void Triple_horario_all_day_weights_valle_llano_and_weekday_punta()
    {
        var q = UteTariffs.Quote(UteTariffKind.ResidencialTripleHorario, MiningSchedule.AllDay, 15, 0, false);
        Assert.Equal((49 * 2.443 + 99 * 5.172 + 20 * 12.034) / 168, q.UyuPerKwh, 6);
        Assert.Equal(1, q.ActiveFraction);
    }

    [Fact]
    public void Valle_only_reduces_both_price_and_active_hours()
    {
        var q = UteTariffs.Quote(UteTariffKind.ResidencialTripleHorario, MiningSchedule.ValleOnly, 15, 0, true);
        Assert.Equal(2.443 * 1.22, q.UyuPerKwh, 6);
        Assert.Equal(7d / 24, q.ActiveFraction, 6);
    }

    [Fact]
    public void Schedules_a_tariff_lacks_fall_back_to_what_it_offers()
    {
        var doble = UteTariffs.Quote(UteTariffKind.ResidencialDobleHorario, MiningSchedule.ValleOnly, 15, 0, false);
        Assert.Equal(MiningSchedule.AvoidPeak, doble.Schedule);
        Assert.Equal(4.771, doble.UyuPerKwh, 6);
        Assert.Equal(MiningSchedule.AllDay, UteTariffs.Normalize(UteTariffKind.ResidencialSimple, MiningSchedule.ValleOnly));
    }

    [Fact]
    public void Compare_lists_cheapest_first() =>
        Assert.Equal((UteTariffKind.GeneralHoraEstacional, 2.096),
            UteTariffs.Compare(15, 250, false)[0] is var best ? (best.Kind, Math.Round(best.UyuPerKwh, 3)) : default);
}

public class EarningsLedgerTests
{
    private static readonly EconomicsAssumptions A = new(134823837323273, 3.125, 60179.24, 0.10, 15, "test");

    [Fact]
    public void Recording_thirty_days_at_one_gigahash_matches_the_static_estimate()
    {
        var ledger = new EarningsLedger();
        for (var day = 0; day < 30; day++)
        {
            ledger.Record(86400, 1e9 * 86400, A);
        }

        Assert.Equal(1.398809, ledger.ExpectedSats, 4);
        Assert.Equal(15 * 24 * 30 / 1000d, ledger.EnergyKwh, 9);
        Assert.Equal(ledger.GrossUsd - ledger.EnergyCostUsd, ledger.NetUsd, 12);
    }

    [Fact]
    public void Excluding_energy_cost_keeps_kwh_but_nets_gross_only()
    {
        var ledger = new EarningsLedger();
        ledger.Record(3600, 1e9 * 3600, A);
        ledger.Record(3600, 1e9 * 3600, A with { CountEnergyCost = false });

        Assert.Equal(0.030, ledger.EnergyKwh, 9);
        Assert.Equal(0.015, ledger.UncountedKwh, 9);
        Assert.Equal(0.015 * 0.10, ledger.EnergyCostUsd, 12);
        Assert.Equal(ledger.GrossUsd - 0.0015, ledger.NetUsd, 12);
    }

    [Fact]
    public void Only_accepted_shares_credit_pps_equivalent_sats()
    {
        var ledger = new EarningsLedger();
        Assert.Equal(0, ledger.RecordShare(false, 1, A));
        var sats = ledger.RecordShare(true, 1, A);
        Assert.Equal(3.125e8 / 134823837323273, sats, 15);
        Assert.Equal((1L, 1L), (ledger.AcceptedShares, ledger.RejectedShares));
    }
}

public class BitcoinAddressTests
{
    [Theory]
    [InlineData("1A1zP1eP5QGefi2DMPTfTL5SLmv7DivfNa", BitcoinNetwork.Mainnet, AddressKind.P2PKH)]
    [InlineData("3J98t1WpEZ73CNmQviecrnyiWrnqRhWNLy", BitcoinNetwork.Mainnet, AddressKind.P2SH)]
    [InlineData("BC1QW508D6QEJXTDG4Y5R3ZARVARY0C5XW7KV8F3T4", BitcoinNetwork.Mainnet, AddressKind.P2WPKH)]
    [InlineData("tb1qrp33g0q5c5txsp9arysrx4k6zdkfs4nce4xj0gdcccefvpysxf3q0sl5k7", BitcoinNetwork.Testnet, AddressKind.P2WSH)]
    [InlineData("bc1p0xlxvlhemja6c4dqv22uapctqupfhlxm9h8z3k2e72q4k9hcz7vqzk5jj0", BitcoinNetwork.Mainnet, AddressKind.P2TR)]
    public void Accepts_valid_addresses(string address, BitcoinNetwork network, AddressKind kind)
    {
        Assert.True(BitcoinAddress.TryParse(address, out var info, out var error), error);
        Assert.Equal((network, kind), (info!.Network, info.Kind));
    }

    [Theory]
    [InlineData("1A1zP1eP5QGefi2DMPTfTL5SLmv7DivfNb")]
    [InlineData("bc1qw508d6qejxtdg4y5r3zarvary0c5xw7kv8f3t5")]
    [InlineData("bc1qw508d6qejxtdg4y5r3zarvary0c5xw7kemeawh")]
    [InlineData("bc1QW508d6qejxtdg4y5r3zarvary0c5xw7kv8f3t4")]
    [InlineData("0x742d35Cc6634C0532925a3b844Bc454e4438f44e")]
    public void Rejects_typos_wrong_checksums_and_foreign_formats(string address) =>
        Assert.False(BitcoinAddress.TryParse(address, out _, out _));

    [Theory]
    [InlineData("5HueCGU8rMjxEXxiPuD5BDku4MkFqeZyd4dZ1jvhTVqvbTLvyTJ")]
    [InlineData("abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about")]
    [InlineData("0c28fca386c7a227600b2fe50b7cae11ec86d3bf1fbe471be89827e19d72aa1d")]
    public void Flags_private_keys_and_seed_phrases(string secret)
    {
        Assert.False(BitcoinAddress.TryParse(secret, out _, out var error));
        Assert.Equal(BitcoinAddress.SecretWarning, error);
    }
}
