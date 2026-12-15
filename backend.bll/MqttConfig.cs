/**
 * Typed MQTT settings (APP-07) bound from appsettings / env.
 *
 * Disabled by default: MQTT devices then stay simulated (APP-04).
 * Enable with MqttConfig__Enabled=true and a reachable broker.
 * Credentials must come from user-secrets or env, never appsettings.
 */

//
//  Imports
//

namespace Backend.BLL;

using System.ComponentModel.DataAnnotations;

//
//  Config
//

public class MqttConfig
{
    public bool Enabled { get; set; }

    [Required(ErrorMessage = "Host is required in MqttConfig")]
    public string Host { get; set; } = "localhost";

    [Range(1, 65535, ErrorMessage = "MqttConfig.Port must be a valid TCP port")]
    public int Port { get; set; } = 1883;

    public string? Username { get; set; }

    public string? Password { get; set; }

    // Devices publish on {TopicPrefix}/devices/{deviceId}/state|availability.
    [Required(ErrorMessage = "TopicPrefix is required in MqttConfig")]
    [RegularExpression(@"^[^#+]+$", ErrorMessage = "MqttConfig.TopicPrefix cannot contain MQTT wildcards")]
    public string TopicPrefix { get; set; } = "alfred";

    [Required(ErrorMessage = "ClientId is required in MqttConfig")]
    public string ClientId { get; set; } = "alfred-backend";

    // Delay between two connection attempts when the broker is down.
    [Range(1, 3600, ErrorMessage = "MqttConfig.ReconnectDelaySeconds must be between 1 and 3600")]
    public int ReconnectDelaySeconds { get; set; } = 5;
}
