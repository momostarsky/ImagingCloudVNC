namespace CloudVNA.Modules.Storage.Domain;

/// <summary>BYOS 存储提供商；V1.0 仅接受 <see cref="S3"/>，其余值预留接口兼容。</summary>
public enum StorageProviderType
{
    S3 = 0,
    AzureBlob = 1,
    Gcs = 2,
}

/// <summary>对象加密模式；M1 必须明确为 SSE-KMS 或信封 AES-256-GCM。</summary>
public enum StorageEncryptionMode
{
    SseKms = 0,
    EnvelopeAesGcm = 1,
}

/// <summary>存储层级/生命周期类别（后续生命周期模块可经正式 CR 扩展）。</summary>
public enum StorageLifecycleClass
{
    Standard = 0,
    InfrequentAccess = 1,
    Archive = 2,
}

/// <summary>Profile 启停状态；不允许物理删除历史 Profile 以保留读取与审计链。</summary>
public enum StorageProfileStatus
{
    Active = 0,
    Disabled = 1,
}
