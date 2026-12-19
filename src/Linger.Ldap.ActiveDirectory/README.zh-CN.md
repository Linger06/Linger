# Linger.Ldap.ActiveDirectory

> 破坏性变更与 2.0 迁移说明见 [Linger 迁移指南](../Linger/MIGRATION.zh-CN.md)。

基于 System.DirectoryServices 的 Active Directory LDAP 客户端实现。

## 功能特点

- Active Directory 用户身份验证与验证
- 与底层 Windows 提供程序一致的同步用户查询与搜索 API
- 通过 `searchBase` 支持 OU 范围查询
- 支持 `Attributes` 属性投影，按需返回字段
- 通过 `LdapConfig.Security` 启用 LDAPS
- `FindUser` 与 `GetUsers` 使用可配置 `SearchFilter`
- 通过 `IActiveDirectoryClient.SearchUsersByFilter` 提供高级过滤查询
- 当 `LdapConfig.Url` 为空时可自动发现域控制器
- 支持通过无参构造使用当前 Windows 域
- 支持通过 `MaxResults` 限制每次查询的结果数量

## 支持的框架

- .NET 10.0
- .NET 9.0
- .NET 8.0
- .NET Standard 2.0

## 安装

```shell
dotnet add package Linger.Ldap.ActiveDirectory
```

## 快速开始

```csharp
using Linger.Ldap.ActiveDirectory;
using Linger.Ldap.Contracts;

var config = new LdapConfig
{
    Url = "dc01.example.com",
    Domain = "example",
    SearchBase = "DC=example,DC=com",
    SearchFilter = "(&(objectClass=user)(sAMAccountName={0}))",
    Security = true,
    MaxResults = 1000,
    Credentials = new LdapCredentials
    {
        BindDn = "serviceAccount",
        BindCredentials = "SecurePassword123!"
    },
    Attributes =
    [
        "displayName",
        "sAMAccountName",
        "mail",
        "department",
        "memberOf"
    ]
};

var ldap = new AdLdapClient(config);
```

使用当前 Windows 域时，可以省略配置：

```csharp
var ldap = new AdLdapClient();
```

无参构造本身不会执行网络 I/O。客户端使用当前 Windows 身份，并在首次 LDAP 操作开始时发现域控制器。

使用依赖注入时，通过 `services.Configure<LdapConfig>(...)` 注册配置，并将 `AdLdapClient` 注册为 `IActiveDirectoryClient` 实现。客户端可直接接收 `IOptions<LdapConfig>`。

## 使用示例

### 验证用户账号密码

```csharp
var (isValid, userInfo) = ldap.ValidateUser("alice", "Password123!");

if (isValid && userInfo is not null)
{
    Console.WriteLine($"DisplayName: {userInfo.DisplayName}");
    Console.WriteLine($"Email: {userInfo.Email}");
}
```

#### ValidateUser 的要求

`ValidateUser` 会验证凭据、确认用户身份并读取资料。调用前请逐项检查以下条件。

1. **用户名和密码有效。** `userName` 不能为 null、空字符串或纯空白，`password` 不能为 null 或空字符串。短账号会使用配置的 `Domain` 拼接为 `DOMAIN\user`，因此 `Domain` 应填 NetBIOS 域名（例如 `EXAMPLE`，与 `msDS-PrincipalName` 的域前缀一致），不要填 DNS 域名。已带域前缀的账号、UPN 或完整 DN 不会重复拼接。
2. **使用域控的实际 DNS 主机名。** 建议配置完整主机名，例如 `dc01.example.com`。`Url` 必须是 DNS 主机名（不能包含 `:端口`），且与域控返回的 `RootDSE.dnsHostName` 一致，比较不区分大小写。IP 会被拒绝，域名、别名或负载均衡地址不能代替实际主机名。`Url` 以 `LDAPS://` 开头而 `Security = false` 时，客户端会自动启用 `Security` 并记录警告。`Url` 留空时会发现当前 Windows 域的域控，之后执行相同检查；发现失败不会被缓存，下次调用会重新尝试。
3. **目录读取权限。** 配置了 `Credentials` 时使用该查询账号，否则使用当前 Windows 身份。该身份需要读取 `RootDSE` 的 `dnsHostName` 和 `defaultNamingContext`、默认域的 `objectSid`，以及匹配用户的 `objectSid` 和 `sAMAccountName`。查询身份可读取匹配用户的 `msDS-PrincipalName` 时将其用于绑定和比对；属性缺失或以 `COMException` 拒绝读取时按第 5 条回退。使用传入的用户凭据绑定后，认证连接可读取 `RootDSE.msDS-PrincipalName` 时比对认证主体，属性缺失或以 `COMException` 拒绝读取时跳过该属性比对。
4. **用户位于搜索子树内。** 非 null 的 `searchBase` 参数优先于 `LdapConfig.SearchBase`；最终范围为 null、空字符串或纯空白时，使用域的默认命名上下文。搜索使用 `SearchScope.Subtree`，递归包含父 OU 下的所有子 OU，无需为每个子 OU 单独配置。身份及资料查询均不追随 referral，不跨域查找用户。
5. **用户身份唯一且一致。** 范围内必须恰好找到一个用户，其 SID 必须属于当前域；认证连接的 RootDSE 可返回 `msDS-PrincipalName` 时还必须与解析出的账号一致，属性缺失或以 `COMException` 拒绝读取时跳过该属性比对。使用 `DOMAIN\user` 登录时，域前缀和账号必须与解析结果一致。查询账号读不到用户的 `msDS-PrincipalName`（属性缺失或读取抛 `COMException`）时，仅当配置了 `Domain` 且登录前缀与之一致（或普通账号/UPN 登录）时才回退为 `Domain\sAMAccountName`，DN 登录无法回退。认证使用内部身份过滤器，`SearchFilter` 只影响业务查询，不能用它额外限制登录用户。
6. **密码通过受保护的绑定验证。** 使用解析出的完整域账号（优先使用用户对象的属性，读不到时回退到提供的域名和 `sAMAccountName`），在同一域控上通过 ADSI Negotiate 验密，并再次检查域控主机名。`Security = false` 时启用签名和密封；`Security = true` 时启用 LDAPS，运行环境需正确配置 TLS 及证书信任。
7. **验密后仍可唯一定位用户资料。** 客户端在同一域控及搜索子树内按原 SID 和账号重新查询，必须恰好找到一条记录。`Attributes` 控制返回的资料字段。属性未返回时，对应字段可能为空，不会逐项检查全部配置属性是否存在；如业务要求姓名或邮箱必填，应另行校验这些字段。

#### 返回值与异常

- 成功返回 `(true, userInfo)`，包含已验证身份对应的资料。
- 用户不在搜索范围、身份或资料不唯一（包括身份查询超过结果上限 `LDAP_SIZELIMIT_EXCEEDED`）、SID 或账号不符合要求时，返回 `(false, null)`。用户验密阶段收到 `ERROR_LOGON_FAILURE`（`0x8007052E`）也返回该结果。
- 地址格式无效（包括带端口的主机名）、任一次域控主机名核对失败、缺少默认命名上下文或域 SID 时，抛出 `InvalidOperationException`。例如配置 `dc01` 而域控返回 `dc01.example.com` 时会抛出异常。
- 其他 `COMException` 以及自动发现域控产生的 `ActiveDirectoryOperationException` 记录后原样抛出，包括查询账号收到相同登录错误、连接失败、读取资料时的目录错误，以及账号被锁定、禁用或密码过期等用户认证错误。调用方应单独处理服务故障，避免向用户显示目录诊断信息。
- 用户名为 null、空或空白，或密码为 null 或空字符串时，抛出参数异常。自动发现域控失败时异常继续向上传播。
- `ValidateUser` 不检查应用角色或组成员授权。需要这类限制时，由应用另外实施。
- 不要在验证失败后调用业务 `FindUser` 补全认证，或退回只验密码的路径，否则可能绕过所需的范围与身份检查。

如果只需验证密码，可使用 `IActiveDirectoryCredentialValidator.ValidateCredentials`。它不读取用户资料、不检查 OU 或组成员关系，也不要求固定域控；无效凭据返回 `false`，连接等故障向上传播。Novell 对应接口为 `ILdapCredentialValidator.ValidateCredentialsAsync`，其密码绑定要求显式配置 `Security = true` 并信任 LDAPS 证书。

#### 诊断日志

通过构造函数传入 `ILogger<AdLdapClient>`，或使用依赖注入提供日志器。手工创建客户端而未传入日志器时，使用 `NullLogger`，不会输出日志。

可在应用日志配置中单独启用此类别的 `Debug` 级别，以下为标准日志配置示例。

```json
{
  "Logging": {
    "LogLevel": {
      "Linger.Ldap.ActiveDirectory.AdLdapClient": "Debug"
    }
  }
}
```

校验失败日志会区分主机名不匹配、域信息不可读、用户匹配数量异常、SID 或账号不一致、资料匹配数量异常等原因。重新抛出的 `COMException` 和自动发现域控产生的 `ActiveDirectoryOperationException` 以 `Error` 级别记录 `Stage`、`Server` 和 `ErrorCode`。读取可选 `msDS-PrincipalName` 属性失败时以 `Warning` 级别记录 `Stage`、`Server` 和 `ErrorCode`，并继续回退或跳过该属性比对，便于区分权限不足与连接中断等目录故障。域控发现之后的阶段依次为 `ReadControllerMetadata`、`ReadDomainSid`、`ResolveIdentity`、`ValidateCredentials`、`ReadProfile`；自动发现阶段为 `ResolveServer`。错误码是异常的 HRESULT，不能仅凭失败阶段认定密码错误。

日志不记录密码、查询账号密码或用户资料正文。现有日志包含登录用户名、服务器名称，异常日志可能包含目录信息，请限制日志访问及保留范围。普通凭据或身份拒绝使用 `Debug` 级别，域控地址、名称和必要域信息异常使用 `Error` 级别。

### 查询单个用户

```csharp
var user = ldap.FindUser("alice");

if (user is not null)
{
    Console.WriteLine($"SamAccountName: {user.SamAccountName}");
    Console.WriteLine($"DN: {user.Dn}");
}
```

### 搜索用户

```csharp
var users = ldap.GetUsers("alice");

foreach (var item in users)
{
    Console.WriteLine($"{item.DisplayName} ({item.Email})");
}
```

### 指定 OU 与自定义凭据查询

```csharp
var customCreds = new LdapCredentials
{
    BindDn = "readonly.user",
    BindCredentials = "ReadonlyPassword123!"
};

var usersInOu = ldap.GetUsers(
    "alice",
    ldapCredentials: customCreds,
    searchBase: "OU=Sales,DC=example,DC=com");
```

### 高级过滤查询

```csharp
IActiveDirectoryClient ldapContract = ldap;

var users = ldapContract.SearchUsersByFilter(
    "(&(objectClass=person)(department=IT)(mail=*))",
    searchBase: "DC=example,DC=com");
```

## 注意事项

- 该实现面向 Windows 环境，依赖 `System.DirectoryServices`。
- 在 .NET 5+ 下实现带有 `[SupportedOSPlatform("windows")]` 标注。
- 当 `Security = true` 时，客户端在 ADSI 连接上启用 `AuthenticationTypes.SecureSocketsLayer`。
- `SearchFilter` 会用于 `FindUser` 与 `GetUsers`，建议使用 `{0}` 占位符。
- `SearchUsersByFilter` 提供 Active Directory 原始过滤器查询。
- 空白用户名和原始过滤器会被拒绝，避免意外执行全目录查询。
- 由于 `System.DirectoryServices` 不提供异步搜索 API，所有操作均为同步调用；应配置提供程序超时来限制网络调用时长。
- 若 `SearchFilter` 格式错误，内部会回退到默认用户过滤模板。
- 查询输入值会在构建 LDAP 过滤器前转义，降低格式破坏和注入风险。
- 绑定用户名会先规范化：已是 `domain\\user`、UPN（`user@domain`）或完整 DN 时不会重复拼接域前缀。
- 当 `LdapConfig.Url` 为空时，ActiveDirectory 实现会尝试自动发现域控制器。
- 无参构造会保持 `SearchBase` 为空，并从发现的服务器根节点开始查询。客户端不会推断 `SearchBase`；如需限制查询范围，应使用配置构造。
- `MaxResults` 必须大于零，用于限制每次查询的结果数量，默认值为 `1000`。
- Client 构造时会生成配置快照。修改原始 `LdapConfig`、凭据或属性列表后，需要创建新的 Client 才会生效。
- 搜索操作中的连接、绑定和目录服务器故障会抛出异常。空列表只表示没有匹配用户。

## 常用用户属性（LdapUserInfo）

- `DisplayName`、`SamAccountName`、`Upn`、`Dn`
- `Email`、`TelephoneNumber`、`Mobile`、`Department`、`Title`
- `Company`、`Manager`、`WhenCreated`、`Status`、`PwdLastSet`
- `MemberOf`、`ProxyAddresses`、`OtherTelephone`、`ProfilePath`、`HomeDirectory`、`ExtensionAttribute1`

`MemberOf`、`ProxyAddresses` 和 `OtherTelephone` 会以字符串数组保留 LDAP 多值属性。

## 依赖项

- System.DirectoryServices
- System.DirectoryServices.AccountManagement
- Linger.Ldap.Contracts

## 相关包

- [Linger.Ldap.Contracts](../Linger.Ldap.Contracts/)：核心 LDAP 接口与数据模型
- [Linger.Ldap.Novell](../Linger.Ldap.Novell/)：基于 Novell 库的跨平台 LDAP 实现
