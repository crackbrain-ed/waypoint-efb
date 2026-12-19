using System.Security.Cryptography;
using WayPoint.Core.Lock;

namespace WayPoint.App;

public sealed class DpapiProtector : IProtector
{
    public byte[] Protect(byte[] plain) => ProtectedData.Protect(plain, null, DataProtectionScope.CurrentUser);

    public byte[] Unprotect(byte[] kept) => ProtectedData.Unprotect(kept, null, DataProtectionScope.CurrentUser);
}
