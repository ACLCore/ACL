namespace ACLPlugins.Notifications.Abstractions;

/// <summary>
/// 管理页上的通道配置。密钥字段留空表示保持已保存的值，页面不会带回明文。
/// </summary>
public sealed class NotificationChannelSettingsForm
{
    public EmailSettingsInput Email { get; set; } = new();
    public WeComSettingsInput WeCom { get; set; } = new();
    public WebhookSettingsInput DingTalk { get; set; } = new();
    public WebhookSettingsInput Feishu { get; set; } = new();
    public SmsSettingsInput Sms { get; set; } = new();
}

public sealed class EmailSettingsInput
{
    public string Host { get; set; } = "";
    public int Port { get; set; } = 587;
    public bool EnableSsl { get; set; } = true;
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public bool ClearPassword { get; set; }
    public bool PasswordSet { get; set; }
    public string From { get; set; } = "";
    public string FromDisplayName { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool Configured { get; set; }
}

public sealed class WeComSettingsInput
{
    public string Webhook { get; set; } = "";
    public string WebhookKey { get; set; } = "";
    public bool ClearWebhookKey { get; set; }
    public bool WebhookKeySet { get; set; }
    public string CorpId { get; set; } = "";
    public int AgentId { get; set; }
    public string AppSecret { get; set; } = "";
    public bool ClearAppSecret { get; set; }
    public bool AppSecretSet { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Configured { get; set; }
}

public sealed class WebhookSettingsInput
{
    public string Webhook { get; set; } = "";
    public string Secret { get; set; } = "";
    public bool ClearSecret { get; set; }
    public bool SecretSet { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Configured { get; set; }
}

public sealed class SmsSettingsInput
{
    public string Provider { get; set; } = "Aliyun";
    public string Endpoint { get; set; } = "https://dysmsapi.aliyuncs.com/";
    public string AccessKeyId { get; set; } = "";
    public string AccessKeySecret { get; set; } = "";
    public bool ClearAccessKeySecret { get; set; }
    public bool AccessKeySecretSet { get; set; }
    public string SignName { get; set; } = "";
    public string TemplateCode { get; set; } = "";
    public string RegionId { get; set; } = "cn-hangzhou";
    public bool Enabled { get; set; } = true;
    public bool Configured { get; set; }
}
