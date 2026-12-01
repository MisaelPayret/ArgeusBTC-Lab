using System.Collections.Immutable;
using ArgeusBTC.Desktop.Services;
using Hwinfo.SharedMemory;

namespace ArgeusBTC.Desktop.Tests;

public class TemperatureMonitoringTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly Sensor Cpu = new(1, 0, "CPU [#0]: AMD Ryzen 7 7730U: Enhanced", "renamed");
    private static readonly Sensor Gpu = new(2, 0, "GPU [#0]: AMD Radeon", "CPU [#0]: renamed GPU");

    [Fact]
    public void Prefers_the_original_cpu_tctl_reading_over_other_sensors()
    {
        var readings = Sample(Now.AddSeconds(-1),
            Reading(Gpu, "CPU (Tctl/Tdie)", 35),
            Reading(Cpu, "CPU Die (average)", 49),
            Reading(Cpu, "CPU (Tctl/Tdie)", 57.3));

        var result = HwinfoTemperatureMonitor.Interpret(readings, Now);

        Assert.Equal(57.3, result.Reading?.Celsius);
        Assert.Equal(Now.AddSeconds(-1), result.Reading?.Timestamp);
        Assert.Contains("CPU (Tctl/Tdie)", result.Reading?.Source);
    }

    [Fact]
    public void Missing_shared_memory_shows_how_to_enable_it()
    {
        var result = HwinfoTemperatureMonitor.Interpret(null, Now);

        Assert.Null(result.Reading);
        Assert.Contains("Shared Memory Support", result.Status);
    }

    [Theory]
    [InlineData(-5001, false)]
    [InlineData(-5000, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void Enforces_the_five_second_freshness_boundary(int millisecondsFromNow, bool accepted)
    {
        var result = HwinfoTemperatureMonitor.Interpret(
            Sample(Now.AddMilliseconds(millisecondsFromNow), Reading(Cpu, "CPU (Tctl/Tdie)", 55)), Now);

        Assert.Equal(accepted, result.Reading is not null);
    }

    [Theory]
    [InlineData("GPU [#0]: AMD Radeon", "CPU (Tctl/Tdie)", "°C", SensorType.Temp, 54)]
    [InlineData("Battery: HP", "CPU (Tctl/Tdie)", "°C", SensorType.Temp, 54)]
    [InlineData("CPU [#0]: AMD", "CPU Core Voltage", "°C", SensorType.Temp, 54)]
    [InlineData("CPU [#0]: AMD", "CPU (Tctl/Tdie)", "°F", SensorType.Temp, 130)]
    [InlineData("CPU [#0]: AMD", "CPU (Tctl/Tdie)", "°C", SensorType.Usage, 54)]
    [InlineData("CPU [#0]: AMD", "CPU (Tctl/Tdie)", "°C", SensorType.Temp, double.NaN)]
    [InlineData("CPU [#0]: AMD", "CPU (Tctl/Tdie)", "°C", SensorType.Temp, 0)]
    [InlineData("CPU [#0]: AMD", "CPU (Tctl/Tdie)", "°C", SensorType.Temp, 150)]
    public void Rejects_non_cpu_incompatible_or_implausible_readings(
        string sensorName, string label, string unit, SensorType type, double value)
    {
        var sensor = new Sensor(3, 0, sensorName, "CPU [#0]: misleading user label");
        var reading = Reading(sensor, label, value, unit, type);

        var result = HwinfoTemperatureMonitor.Interpret(Sample(Now, reading), Now);

        Assert.Null(result.Reading);
    }

    [Fact]
    public void A_high_but_plausible_temperature_is_still_shown_for_information()
    {
        var result = HwinfoTemperatureMonitor.Interpret(
            Sample(Now, Reading(Cpu, "CPU (Tctl/Tdie)", 115)), Now);

        Assert.Equal(115, result.Reading?.Celsius);
    }

    [Fact]
    public void Acpi_converts_tenths_of_kelvin_and_shows_the_hottest_valid_zone()
    {
        var result = AcpiThermalZoneMonitor.Interpret(
        [
            new("\\_TZ.SKIN", 3082),
            new("\\_TZ.THRM", 3472),
            new("\\_TZ.BAD", 0),
            new("\\_TZ.HOT", 4500),
        ], Now);

        Assert.Equal(74.05, result.Reading!.Celsius, 6);
        Assert.Equal(Now, result.Reading?.Timestamp);
        Assert.Equal("ACPI · \\_TZ.THRM", result.Reading?.Source);
        Assert.Contains("Aproximada", result.Status);
    }

    [Fact]
    public void Acpi_without_valid_zones_has_no_reading()
    {
        Assert.Null(AcpiThermalZoneMonitor.Interpret([], Now).Reading);
        Assert.Null(AcpiThermalZoneMonitor.Interpret([new("\\_TZ.THRM", double.NaN)], Now).Reading);
    }

    [Fact]
    public void Chain_prefers_hwinfo_and_falls_back_to_acpi_only_when_hwinfo_has_no_reading()
    {
        var hwinfo = new TemperatureObservation(new(57, Now, "HWiNFO · CPU"), "real");
        var acpi = new TemperatureObservation(new(74, Now, "ACPI · \\_TZ.THRM"), "aprox");
        var missing = new TemperatureObservation(null, "Abrí HWiNFO");
        var fallbackCalls = 0;

        using var preferred = new CpuTemperatureMonitor(() => hwinfo, () => { fallbackCalls++; return acpi; });
        using var fallback = new CpuTemperatureMonitor(() => missing, () => acpi);
        using var none = new CpuTemperatureMonitor(() => missing, () => new(null, "sin ACPI"));

        Assert.Same(hwinfo, preferred.Read());
        Assert.Equal(0, fallbackCalls);
        Assert.Same(acpi, fallback.Read());
        Assert.Same(missing, none.Read());
    }

    private static SensorReadings Sample(DateTimeOffset time, params SensorReading[] readings) =>
        new(time, readings.ToImmutableArray(), readings.Select(r => r.Sensor).Distinct().ToImmutableArray());

    private static SensorReading Reading(
        Sensor sensor, string label, double value, string unit = "°C", SensorType type = SensorType.Temp) =>
        new(1, type, label, "user label", unit, value, value, value, value, sensor);
}
