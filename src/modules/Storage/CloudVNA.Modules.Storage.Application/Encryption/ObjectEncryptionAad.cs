using System.Globalization;
using System.Text;

namespace CloudVNA.Modules.Storage.Application.Encryption;

/// <summary>信封加密 AAD：绑定 tenantId、storageProfileId 与 objectId，防止跨对象/跨租户搬运密文。</summary>
public sealed class ObjectEncryptionAad : IEquatable<ObjectEncryptionAad>
{
    public ObjectEncryptionAad(Guid tenantId, Guid storageProfileId, Guid objectId)
    {
        if (tenantId == Guid.Empty) throw new ArgumentException("TenantId 不能为空。", nameof(tenantId));
        if (storageProfileId == Guid.Empty)
            throw new ArgumentException("StorageProfileId 不能为空。", nameof(storageProfileId));
        if (objectId == Guid.Empty) throw new ArgumentException("ObjectId 不能为空。", nameof(objectId));
        TenantId = tenantId;
        StorageProfileId = storageProfileId;
        ObjectId = objectId;
    }

    public Guid TenantId { get; }

    public Guid StorageProfileId { get; }

    public Guid ObjectId { get; }

    /// <summary>AEAD AAD 唯一规范形式：<c>{tenantId:D}/{storageProfileId:D}/{objectId:D}</c>（小写十六进制，UTF-8）。</summary>
    public string CanonicalValue =>
        string.Create(CultureInfo.InvariantCulture, $"{TenantId:D}/{StorageProfileId:D}/{ObjectId:D}");

    public byte[] ToCanonicalBytes() => Encoding.UTF8.GetBytes(CanonicalValue);

    /// <summary>KMS EncryptionContext：与 AAD 同源字段，把 KMS 数据密钥封装绑定到具体对象。</summary>
    public IReadOnlyDictionary<string, string> ToKmsEncryptionContext() => new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["tenantId"] = TenantId.ToString("D", CultureInfo.InvariantCulture),
        ["storageProfileId"] = StorageProfileId.ToString("D", CultureInfo.InvariantCulture),
        ["objectId"] = ObjectId.ToString("D", CultureInfo.InvariantCulture),
    };

    public bool Equals(ObjectEncryptionAad? other) => other is not null
        && TenantId == other.TenantId
        && StorageProfileId == other.StorageProfileId
        && ObjectId == other.ObjectId;

    public override bool Equals(object? obj) => Equals(obj as ObjectEncryptionAad);

    public override int GetHashCode() => HashCode.Combine(TenantId, StorageProfileId, ObjectId);

    public override string ToString() => CanonicalValue;
}
