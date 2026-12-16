#if DEBUG
using System.Text.Json.Serialization;
using Endless.Apple.Protocol;

namespace Endless.Apple.iOS;

[JsonSerializable(typeof(WorldConversationDiagnostic))]
[JsonSerializable(typeof(WorldSkillRequestDiagnostic))]
internal partial class ConversationDiagnosticJsonContext : JsonSerializerContext {}
#endif
