using System.Text.Json.Nodes;
using AwesomeAssertions;
using Kora.Core.Diagnostics;
using Kora.Windows.Storage;

namespace Kora.Windows.IntegrationTests.Storage;

public sealed partial class WindowsSqliteEvidenceSinkTests
{
    [Theory]
    [InlineData("Host")]
    [InlineData("Trace")]
    [InlineData("ExceptionType")]
    [InlineData("ApprovalId")]
    [InlineData("AuditCorrelationId")]
    public void Missing_nullable_diagnostic_fields_are_not_equivalent_to_explicit_nulls(string field)
    {
        var fields = JsonNode.Parse(WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(Bootstrap()))!.AsObject();
        fields.Remove(field).Should().BeTrue();
        var read = () => WindowsSqliteEvidenceSink.DecodeDiagnostic(fields.ToJsonString());
        read.Should().ThrowExactly<InvalidDataException>().WithMessage("*field is missing*");
    }

    [Fact]
    public void Diagnostic_decode_preserves_shape_failures_including_escaped_duplicate_keys()
    {
        var payload = WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(Bootstrap());
        foreach (var duplicate in new[]
        {
            payload.Insert(1, "\"EventId\":1,"),
            payload.Insert(1, "\"\\u0045ventId\":1,"),
            payload.Replace("\"Properties\":{", "\"Properties\":{\"kora.\\u0062ootstrap\":null,", StringComparison.Ordinal),
            payload.Replace("\"EvidenceId\":{", "\"EvidenceId\":{\"\\u0056alue\":null,", StringComparison.Ordinal),
        })
        {
            var read = () => WindowsSqliteEvidenceSink.DecodeDiagnostic(duplicate);
            read.Should().ThrowExactly<InvalidDataException>().WithMessage("*Duplicate*");
        }
        var wrongCase = () => WindowsSqliteEvidenceSink.DecodeDiagnostic(
            payload.Replace("\"Host\"", "\"host\"", StringComparison.Ordinal));
        wrongCase.Should().ThrowExactly<InvalidDataException>().WithMessage("*field is missing*");
        foreach (var malformed in new[]
        {
            payload.Insert(1, "\"Unexpected\":null,"),
            payload.Insert(1, "\"Unexpected\":" + new string('[', 17) + new string(']', 17) + ","),
            payload + "{}",
        })
        {
            var read = () => WindowsSqliteEvidenceSink.DecodeDiagnostic(malformed);
            read.Should().Throw<System.Text.Json.JsonException>();
        }
    }

    [Fact]
    public void Signature_encoding_roundtrips_and_legacy_absent_field_remains_compatible()
    {
        var signature = ReportSignature();
        var envelope = Bootstrap() with { ExceptionType = signature.ExceptionType, ExceptionReport = signature };
        var payload = WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(envelope);
        WindowsSqliteEvidenceSink.DecodeDiagnostic(payload).ExceptionReport.Should().Be(signature);
        var legacy = JsonNode.Parse(payload)!.AsObject();
        legacy.Remove("ExceptionReport");
        var restored = WindowsSqliteEvidenceSink.DecodeDiagnostic(legacy.ToJsonString());
        restored.ExceptionType.Should().Be(signature.ExceptionType);
        restored.ExceptionReport.Should().BeNull();
        restored.SchemaVersion.Should().Be(1);
    }

    [Theory]
    [InlineData("fingerprint")]
    [InlineData("stack")]
    [InlineData("format")]
    [InlineData("missing")]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("type")]
    public void Invalid_present_signatures_are_rejected_instead_of_silently_removed(string corruption)
    {
        var signature = ReportSignature();
        var envelope = Bootstrap() with { ExceptionType = signature.ExceptionType, ExceptionReport = signature };
        var payload = JsonNode.Parse(WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(envelope))!;
        var data = payload["ExceptionReport"]!;
        switch (corruption)
        {
            case "fingerprint": data["Fingerprint"] = new string('0', 64); break;
            case "stack": data["StackTrace"] = "C:\\private\\source.cs:line 123"; break;
            case "format": data["FormatVersion"] = 2; break;
            case "missing": data.AsObject().Remove("StackTrace"); break;
            case "unknown": data["Unknown"] = true; break;
            case "type": payload["ExceptionType"] = "System.Exception"; break;
        }
        var encoded = payload.ToJsonString();
        if (string.Equals(corruption, "duplicate", StringComparison.Ordinal))
        {
            var original = data.ToJsonString();
            encoded = encoded.Replace(original, original[..^1] + ",\"FormatVersion\":1}", StringComparison.Ordinal);
        }
        var read = () => WindowsSqliteEvidenceSink.DecodeDiagnostic(encoded);
        if (corruption is "missing" or "unknown") { read.Should().Throw<System.Text.Json.JsonException>(); }
        else { read.Should().Throw<InvalidDataException>(); }
    }

    [Fact]
    public void Admission_rejects_bad_signature_before_writing()
    {
        var signature = ReportSignature();
        var invalid = Bootstrap() with
        {
            ExceptionType = signature.ExceptionType,
            ExceptionReport = signature with { Fingerprint = "invalid" },
        };
        var encode = () => WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(invalid);
        encode.Should().Throw<InvalidDataException>();
        var mismatched = invalid with { ExceptionReport = signature, ExceptionType = "System.Exception" };
        var encodeMismatch = () => WindowsSqliteEvidenceSink.EncodeDailyDiagnostic(mismatched);
        encodeMismatch.Should().Throw<InvalidDataException>();
    }

    private static ExceptionReportSignature ReportSignature()
    {
        return ExceptionReportSignature.Create("System.IO.IOException", "Fixture.Worker::Run(System.Int32)\nFixture.Host::Start()");
    }
}
