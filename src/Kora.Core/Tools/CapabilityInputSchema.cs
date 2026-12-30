using System.Text.Json;
using Kora.Core.Configuration.RegisteredSettings;

namespace Kora.Core.Tools;

/// <summary>Shared schemas for host-owned tools, independent of provider or transport framing.</summary>
public static class CapabilityInputSchema
{
    public static void Write(Utf8JsonWriter writer, CapabilityDescriptor descriptor,
        bool includeEmptyRequired = false, bool boundedOffset = false)
    {
        writer.WriteStartObject();
        writer.WriteString("type", "object");
        writer.WriteBoolean("additionalProperties", false);
        writer.WriteStartObject("properties");
        if (descriptor.Input == CapabilityInputShape.McpOperation)
        {
            writer.WriteStartObject("kind");
            writer.WriteString("type", "string");
            writer.WriteStartArray("enum");
            foreach (var kind in new[] { "tool", "resource", "template", "prompt" }) { writer.WriteStringValue(kind); }
            writer.WriteEndArray();
            writer.WriteEndObject();
            foreach (var name in new[] { "identity", "arguments" })
            {
                writer.WriteStartObject(name);
                writer.WriteString("type", "string");
                writer.WriteNumber("minLength", 1);
                writer.WriteNumber("maxLength", descriptor.Limits.MaximumInputUtf8Bytes);
                writer.WriteEndObject();
            }
        }
        else if (descriptor.Input == CapabilityInputShape.ScriptRun)
        {
            writer.WriteStartObject("script");
            writer.WriteString("type", "string");
            writer.WriteString("description", "The complete PowerShell script.");
            writer.WriteNumber("minLength", 1);
            writer.WriteNumber("maxLength", descriptor.Limits.MaximumInputUtf8Bytes);
            writer.WriteEndObject();
            writer.WriteStartObject("purpose");
            writer.WriteString("type", "string");
            writer.WriteString("description", "One plain-English sentence saying what the script does for the user.");
            writer.WriteNumber("minLength", 1);
            writer.WriteNumber("maxLength", Scripts.ConversationScriptRequest.MaximumPurposeLength);
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.SurfaceVisibility)
        {
            writer.WriteStartObject("action");
            writer.WriteString("type", "string");
            writer.WriteStartArray("enum");
            foreach (var action in SurfaceVisibilityTool.Actions) { writer.WriteStringValue(SurfaceVisibilityTool.Name(action)); }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.Notification)
        {
            writer.WriteStartObject("message");
            writer.WriteString("type", "string");
            writer.WriteNumber("minLength", 1);
            writer.WriteNumber("maxLength", NotifyUserTool.MaximumLength);
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.SettingsQuery)
        {
            writer.WriteStartObject("query");
            writer.WriteString("type", "string");
            writer.WriteNumber("minLength", 1);
            writer.WriteNumber("maxLength", SettingsNavigationTool.MaximumQueryLength);
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.ScreenCapture)
        {
            writer.WriteStartObject("target");
            writer.WriteString("type", "string");
            writer.WriteStartArray("enum");
            writer.WriteStringValue("all");
            writer.WriteStringValue("monitor");
            writer.WriteStringValue("window");
            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteStartObject("monitor");
            writer.WriteString("type", "string");
            writer.WriteString("description", "Windows display number, primary, left, middle, right, top or bottom.");
            writer.WriteNumber("maxLength", 32);
            writer.WriteEndObject();
            writer.WriteStartObject("window");
            writer.WriteString("type", "string");
            writer.WriteString("description", "Application name or window title words.");
            writer.WriteNumber("minLength", 1);
            writer.WriteNumber("maxLength", Kora.Core.Screen.ScreenCaptureRequest.MaximumWindowQueryLength);
            writer.WriteEndObject();
            writer.WriteStartObject("includeKoraWindows");
            writer.WriteString("type", "boolean");
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.InventoryQuery)
        {
            Integer(writer, "offset", 0, boundedOffset ? int.MaxValue : null);
            Integer(writer, "count", 1, descriptor.Limits.MaximumRecords);
            writer.WriteStartObject("query");
            writer.WriteString("type", "string");
            writer.WriteNumber("minLength", 1);
            writer.WriteNumber("maxLength", InventoryQuery.MaximumFilterLength);
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.ReleaseVersion)
        {
            writer.WriteStartObject("version");
            writer.WriteString("type", "string");
            writer.WriteNumber("minLength", 5);
            writer.WriteNumber("maxLength", 64);
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.Page)
        {
            Integer(writer, "offset", 0, boundedOffset ? int.MaxValue : null);
            Integer(writer, "count", 1, descriptor.Limits.MaximumRecords);
        }
        else if (descriptor.Input is CapabilityInputShape.SessionId or CapabilityInputShape.SessionSubject)
        {
            writer.WriteStartObject("id");
            writer.WriteString("type", "string");
            writer.WriteNumber("minLength", 36);
            writer.WriteNumber("maxLength", 36);
            writer.WriteString("pattern", "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$");
            writer.WriteEndObject();
            if (descriptor.Input == CapabilityInputShape.SessionSubject)
            {
                writer.WriteStartObject("name");
                writer.WriteString("type", "string");
                writer.WriteNumber("minLength", 1);
                writer.WriteNumber("maxLength", Kora.Core.Hosting.SessionName.MaximumScalars);
                writer.WriteString("description", "Complete NFC readable name explicitly supplied by the original user; never model authority.");
                writer.WriteEndObject();
            }
        }
        else if (descriptor.Input == CapabilityInputShape.Id)
        {
            writer.WriteStartObject("id");
            writer.WriteString("type", "string");
            writer.WriteStartArray("enum");
            if (string.Equals(descriptor.Id, ReadOnlyCapabilityCatalog.Get, StringComparison.Ordinal))
            {
                foreach (var item in ReadOnlyCapabilityCatalog.Descriptors) { writer.WriteStringValue(item.Id); }
            }
            else { writer.WriteStringValue(ReadOnlyCapabilityCatalog.LocalRuntimeId); }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.WebPageAddress)
        {
            writer.WriteStartObject("address");
            writer.WriteString("type", "string");
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.MetadataReference)
        {
            writer.WriteStartObject("ref");
            writer.WriteString("type", "string");
            writer.WriteNumber("minLength", 32);
            writer.WriteNumber("maxLength", 32);
            writer.WriteEndObject();
        }
        else if (descriptor.Input == CapabilityInputShape.ProviderSettings)
        {
            writer.WriteStartObject("service");
            writer.WriteString("type", "string");
            writer.WriteStartArray("enum");
            foreach (var service in Providers.ProviderProfileRules.ServiceChoices)
            {
                if (service != Providers.ProviderService.Unset
                    || string.Equals(descriptor.Id, ProviderSettingsTools.Propose, StringComparison.Ordinal))
                { writer.WriteStringValue(service.ToString()); }
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
            if (string.Equals(descriptor.Id, ProviderSettingsTools.Models, StringComparison.Ordinal))
            {
                Integer(writer, "offset", 0, int.MaxValue);
                Integer(writer, "count", 1, descriptor.Limits.MaximumRecords);
            }
            if (descriptor.Id is ProviderSettingsTools.Model or ProviderSettingsTools.Propose)
            {
                foreach (var field in string.Equals(descriptor.Id, ProviderSettingsTools.Model, StringComparison.Ordinal)
                    ? new[] { "model" } : ["model", "reasoning", "context", "account"])
                {
                    writer.WriteStartObject(field);
                    writer.WriteString("type", "string");
                    writer.WriteEndObject();
                }
            }
            if (string.Equals(descriptor.Id, ProviderSettingsTools.Propose, StringComparison.Ordinal))
            {
                Integer(writer, "revision", 1, null);
                writer.WriteStartObject("clearModel");
                writer.WriteString("type", "boolean");
                writer.WriteEndObject();
            }
        }
        else if (descriptor.Input == CapabilityInputShape.SessionModelProposal)
        {
            writer.WriteStartObject("service");
            writer.WriteString("type", "string");
            writer.WriteStartArray("enum");
            foreach (var service in Providers.ProviderProfileRules.ActiveServices)
            { writer.WriteStringValue(service.ToString()); }
            writer.WriteEndArray();
            writer.WriteEndObject();
            foreach (var field in new[] { "model", "reasoning", "context", "account" })
            {
                writer.WriteStartObject(field);
                writer.WriteString("type", "string");
                writer.WriteEndObject();
            }
            Integer(writer, "binding", 1, null);
            writer.WriteStartObject("reset");
            writer.WriteString("type", "boolean");
            writer.WriteBoolean("const", true);
            writer.WriteEndObject();
        }
        writer.WriteEndObject();
        if (descriptor.Input == CapabilityInputShape.SessionModelProposal)
        {
            // {service}, {service,model,...} or {reset:true}; the turn's own chat is never an input.
            writer.WriteNumber("minProperties", 1);
        }
        if (descriptor.Input == CapabilityInputShape.SessionSubject)
        {
            // Empty input selects the current conversation; id and name are mutually exclusive.
            writer.WriteNumber("maxProperties", 1);
        }
        var required = descriptor.Input switch
        {
            CapabilityInputShape.Id or CapabilityInputShape.SessionId => "id",
            CapabilityInputShape.WebPageAddress => "address",
            CapabilityInputShape.MetadataReference => "ref",
            CapabilityInputShape.ProviderSettings => "service",
            CapabilityInputShape.SettingsQuery => "query",
            CapabilityInputShape.Notification => "message",
            CapabilityInputShape.SurfaceVisibility => "action",
            CapabilityInputShape.McpOperation => "kind",
            CapabilityInputShape.ScriptRun => "script",
            _ => null,
        };
        if (required is not null || includeEmptyRequired)
        {
            writer.WriteStartArray("required");
            if (required is not null) { writer.WriteStringValue(required); }
            if (descriptor.Input == CapabilityInputShape.McpOperation)
            {
                writer.WriteStringValue("identity");
                writer.WriteStringValue("arguments");
            }
            if (descriptor.Input == CapabilityInputShape.ScriptRun) { writer.WriteStringValue("purpose"); }
            if (string.Equals(descriptor.Id, ProviderSettingsTools.Model, StringComparison.Ordinal))
            { writer.WriteStringValue("model"); }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    private static void Integer(Utf8JsonWriter writer, string name, int minimum, int? maximum)
    {
        writer.WriteStartObject(name);
        writer.WriteString("type", "integer");
        writer.WriteNumber("minimum", minimum);
        if (maximum is { } value) { writer.WriteNumber("maximum", value); }
        writer.WriteEndObject();
    }
}
