# Linger 2.0 迁移指南

[English](MIGRATION.md) | [中文](MIGRATION.zh-CN.md)

本指南面向从 1.x 或 2.0 预览版升级的用户。请先核对部署配置，再按包查阅 API 替代方案和迁移示例。

## 2.1.0-preview.1 的行为变更

AD `ValidateUser` 的签名保持不变。请分别处理 `(false, null)` 和目录故障。用户凭据或身份被拒绝仍返回失败。域控地址、名称或必要域信息异常会抛出 `InvalidOperationException`，查询账号登录失败和其他目录操作的 `COMException` 会原样抛出。升级前请验证两种失败路径，避免将服务故障提示为密码错误。

## 升级到 2.0.0 前的检查

即使调用代码能够编译，数据格式、筛选结果和失败处理也可能变化。

### 部署前：先配置身份和传输安全

| 组件 | 必做配置 / 新行为 | 如何验收 |
| --- | --- | --- |
| LDAP 身份和密码 | 原先忽略资料、只取 `IsValid` 的调用方请改用 AD `ValidateCredentials` 或 Novell `ValidateCredentialsAsync`（注入 `IActiveDirectoryCredentialValidator` / `ILdapCredentialValidator`）。只验凭据不检查 OU 或组。依赖资料或 OU 的调用方保留 `ValidateUser` / `ValidateUserAsync`：必须能确认唯一资料，不按显示名或业务过滤器取第一条；失败时不要退回只验密码。 | `LdapConfig.Security` 默认 `false`；AD 验密默认用签名和密封的 Negotiate，Novell 带用户或服务密码须显式设为 `true` 并信任 LDAPS 证书。**仅资料验证**：AD 使用实际域控 DNS 名并能读取域 SID、用户 SID 和规范账号；Novell 需支持 Who Am I，且用户能读取自身资料。见 [Novell](../Linger.Ldap.Novell/README.zh-CN.md) / [AD](../Linger.Ldap.ActiveDirectory/README.zh-CN.md)。 |
| SMTP（含 ASP.NET Core 封装） | 要求 STARTTLS 的服务设置 `UseStartTls=true`；连接即 TLS 的服务只设置 `UseSsl=true`。两项均开时以 STARTTLS 为准。两个开关默认均关闭，此时只允许匿名明文；只要 `UserName` 或 `Password` 非空，就拒绝明文。过去依赖 `UseSsl=true` 自动协商 STARTTLS 的部署必须改配。 | 在测试环境按服务端实际 TLS 模式发送；不能协商 TLS 时应失败，而非降级。见 [Email](../Linger.Email/README.zh-CN.md)。 |
| SFTP | 密码或私钥认证都必须设置 `SftpFileSystemOptions.HostKeyFingerprintSha256`，值为 `SHA256:` 加 43 个无填充的 Base64 字符。`CertificatePath` 是客户端私钥，不验证服务器身份。 | 经可信独立渠道核对服务器指纹后再部署；缺失、格式错误或不匹配均不得继续。主机换钥需先核验新指纹，再更新配置并重建客户端。见 [SFTP](../Linger.FileSystem.Sftp/README.zh-CN.md)。 |
| WinForms 示例 | 启动前分别设置 `LINGER_WINFORMS_API_ORIGIN` 和 `LINGER_WINFORMS_REFRESH_ORIGIN`，即使同源也要设置两项。只填 `https://主机[:端口]`，表单内再填完整端点。两条客户端管线均不自动跟随重定向。 | 配置变更后重启。核对配置来源下的所有路径都可信，不要信任托管其他不可信应用的共享来源。见 [示例配置](../../examples/Linger.HttpClient.WinForms/README.zh-CN.md)。 |
| ASP.NET Core 错误响应 | `ToActionResult` 和 `ToHttpResult` 的 500–599 响应保留状态码，但只返回通用 `title` 和 `detail`，不再返回应用错误码、异常消息或 `errors` 扩展。4xx 字段错误行为不变。 | 客户端按状态码处理服务故障，不再解析 5xx 原始文本或依赖 `errors`；将诊断信息保留在服务端日志。 |

### 数据、文件和调用方行为

| 模块 | 现在的行为 | 升级动作 |
| --- | --- | --- |
| Excel（两个提供程序） | 文件先写临时文件，成功后替换目标；导出失败保留旧文件。自动导入已匹配的非空单元格，若不能转换，会抛出注明位置的 `InvalidCastException`，不再静默保留默认值。 | 需要跳过坏值、记录问题后继续导入时，使用显式 `ExcelRow` 映射。 |
| Excel 数值、NPOI | 对支持的整数，如果提供程序写成数值会损失精度，则导出为精确文本；以前因 `UInt64` 溢出而拒绝的值仍可能抛错。NPOI 转换 `.xls` 时保留全部工作表、原名、顺序及日期系统；同名克隆不再覆盖原副本；转换和跨工作簿复制保留错误单元格的类型和错误码，不再写成普通数字。 | 长编号按文本或数值读取；不要依赖转换后只剩 `Sheet1`。详见 [Excel 契约](../Linger.Excel.Contracts/README.zh-CN.md)。 |
| `Linger.HttpClient.Standard` | 整文件下载仅接受 `200`、`203`，包括合法空文件；其他 2xx 返回失败且保留目标。正文长度已知时，实际字节数不符也会失败，不替换目标；未声明长度的流仍可下载。标准客户端的无返回值写操作不再解析成功正文；旧 `IHttpClient` 实现保留原分派。旧目标的字符串和字节数组读取超时会结束调用方等待，但底层 I/O 未必立即停止。 | 需要 `202` 状态正文、`206` 分段或原始响应时使用 `SendAsync`，自行处理正文和响应生命周期。 |
| 本地文件、FTP | 本地上传先校验自己的临时文件；`CleanupOnValidationFailure=false` 保留的是诊断用临时文件，而非正式目标。FTP 覆盖上传不再先删除目标，最终重命名不自动重试。`FileHelper.CopyDir` 拒绝已有链接或目录联接的目标路径。 | 复制时传入实际目录；确认 FTP 服务器支持重命名替换。提交回执丢失时先核对远端内容，勿盲目重传。 |
| FTP 删除、SFTP 上传 | FTP `DeleteAsync` 不再自动重发删除命令；SFTP 对可定位流仍可重试临时文件传输，但最终重命名（含覆盖）只执行一次。 | 回执丢失不代表操作未执行。先核对远端文件及版本，再决定是否重试，以免误删或覆盖其他写入者的新文件。 |
| SQLite 表枚举 | `GetTableNames` 和 `GetTableNamesAsync` 现在会列出原先漏掉的 `sqliteOrders` 等用户表；仍排除以 `sqlite_` 开头的系统表。 | 枚举结果可能增加，无需变更数据库结构。 |
| `DataTable` 删除行 | JSON 和两个 Excel 提供程序导出表或数据集时跳过 `Deleted` 行，保留其他行的顺序，不改变源表状态。SQL Server 批量插入的成功返回值不再包含删除行；全为删除行时返回 0。 | 不要为导出调用 `AcceptChanges()`。需要已删除记录时请显式读取 `DataRowVersion.Original`；批量插入结果不一定等于 `Rows.Count`。 |
| SQL Server 批量插入（事务行为不变） | `BulkInsert` 和 `BulkInsertAsync` 不保证整次导入原子性；后续批次失败时，前面批次可能已经提交。 | 失败后按业务键对账，不要直接重跑全部数据。需要整次回滚时，请使用显式传入 `SqlTransaction` 的 `SqlBulkCopy`。 |
| `Linger.Json` | `DataTable` 的 `byte[]` 写为 Base64，读回为字符串；列名裁剪会碰撞或变空时保留原名。混合数值列可能为 `object`，以保留各单元格的数值精度。 | 不要将混合列整列强转为 `double`；仅按已知字段类型解码 Base64。旧的 `"System.Byte[]"` 不含原始字节，不能靠升级还原。见 [JSON 迁移指南](../Linger.Json/MIGRATION.zh-CN.md)。 |
| 搜索与反射 | `SearchParameters`（AND）与非空的 `SearchOrParameters`（组内 OR）取交集，全文筛选可处理 `null` 属性。反射映射跳过 `Deleted` 行；无法继续解析属性路径时不再死循环，`TrySetProperty` 不再把嵌套选择器误写到根对象上。 | 旧查询可能返回更少行；显式给子对象赋值，不要依赖嵌套选择器。 |
| EF、后台任务 | EF 全局过滤器支持继承分支及影子属性；审计拦截器不吞保存异常，也不自动重试。仅当提交前失败且调用方主动在同一 `DbContext` 再次保存时，才为未实现 `ISoftDelete` 的实体重建待写审计行。后台队列会等待当前工作项的异步作用域释放，再处理下一项。 | 检查自定义过滤器和释放逻辑。只传主键软删除不再写回未加载的业务列；不要依赖 `Remove` 顺带更新未跟踪的字段。需要完整审计快照时先加载实体。Dapper 未变，无需数据库迁移。 |

## 直接替代

| 原包 | 已删除 API | 替代方式 | 替代项位置 | 说明 |
| --- | --- | --- | --- | --- |
| `Linger.Utils` | `DataTable.ToListAsync<T>()` | `DataTable.ToList<T>()` | `Linger.Reflection` | 需要引用 `Linger.Reflection`；被删除的方法只是使用 `Task.FromResult` 包装基于反射的同步映射。 |
| `Linger.Utils` | 基于反射的 `DataTable.ToList<T>()` | `DataTable.ToList<T>()` | `Linger.Reflection` | 需要引用 `Linger.Reflection`。不需要运行时反射时，请使用 `Linger.Utils` 中的映射器或工厂重载。 |
| `Linger.Reflection` | `DataTable.ToList<T>(parallelProcessingThreshold: ...)` | `DataTable.ToList<T>()` | `Linger.Reflection` | 已移除自动并行映射；反射重载现在按顺序映射行。需要可预测性能和更高可读性时，请使用显式映射器重载。 |
| `Linger.Utils` | `DataTable.ToListAsync<T>(Func<DataRow, T>)` | `DataTable.ToList<T>(Func<DataRow, T>)` | `Linger.Utils` | 被删除的方法只是使用 `Task.FromResult` 包装同步映射。 |
| `Linger.Utils` | `DataTable.ToListAsync<T>(Func<T>, IReadOnlyDictionary<string, Action<T, object?>>)` | `DataTable.ToList<T>(Func<T>, IReadOnlyDictionary<string, Action<T, object?>>)` | `Linger.Utils` | 被删除的方法只是使用 `Task.FromResult` 包装同步映射。 |
| `Linger.Utils` | `RetryHelper.ExecuteAsync(Func<Task...>)` | `ExecuteAsync(Func<CancellationToken, Task...>)` | `Linger.Utils` | 接收并向实际操作传递取消令牌。省略 `shouldRetry` 时不再重试所有异常；需要重试时必须显式传入谓词。 |
| `Linger.Utils` | 不支持结果策略的 `RetryHelper.ExecuteAsync<T>` | `ExecuteAsync<T>(..., shouldRetryResult: ...)` | `Linger.Utils` | 泛型 API 现在可直接重试失败结果；达到最大次数后返回最后一次结果。公共签名已变化，调用方需要重新编译。 |
| `Linger.FileSystem` | `FileOperationResult.FileSize` | 本地使用 `GetFileSize(...)`；远程使用 `GetFileSizeAsync(...)` | `Linger.FileSystem` | 操作结果不再携带大小元数据，仅在需要时查询。 |
| `Linger.FileSystem` | `FileOperationResult.FullFilePath` / `FileHash` | `UploadedInfo.FullFilePath` / `HashData` | `Linger.FileSystem.Local` | 实现特有元数据仅由本地命名上传 API 返回。 |
| `Linger.FileSystem` | 本地命名版 `UploadAsync(...)` 重载 | `UploadWithNamingAsync(...)` 或 `UploadFileWithNamingAsync(...)` | `Linger.FileSystem.Local` | 公共 `UploadAsync` 现在仅表示从流上传到指定路径。 |
| `Linger.Utils` | 为 `ParameterList.Parameters` 整体赋值 | 修改 `Parameters` 集合，或调用 `SetValue`、`Add`、`Remove`、`Clear` | `Linger.Utils` | 字典引用已改为只读，不能再整体替换或设为 `null`。 |
| `Linger.Utils` | `GuidCode.NewDateGuid` | `Guid.NewGuid().ToString("N")`；.NET 9+ 可使用 `Guid.CreateVersion7().ToString("N")` | .NET BCL | 被删除的 10 位标识只有 4 位 Base36 随机字符，无法可靠保证唯一。短业务码必须配合唯一约束和冲突重试。 |
| `Linger.Utils` | `GuidCode.CreateVersion7()` | `Guid.CreateVersion7()` | .NET BCL（.NET 9+） | 被删除的方法只是转发 BCL，且仅在 .NET 9 及更高版本存在，导致公开 API 随目标框架变化。 |
| `Linger.Utils` | `JsonExtensions.Serialize<T>` / `SerializeJson<T>(...)` | `JsonSerializer.Serialize(...)` | .NET BCL | 旧实现使用 `DataContractJsonSerializer`。 |
| `Linger.Utils` | `JsonExtensions.DeserializeJson<T>(...)` | `JsonSerializer.Deserialize<T>(...)` | .NET BCL | 旧实现使用 `DataContractJsonSerializer`。 |
| `Linger.Utils` | `JsonExtensions.ToJsonString(...)` | `JsonSerializer.Serialize(...)` | .NET BCL | 包装方法没有增加序列化能力，且无法保证 Native AOT 兼容性。 |
| `Linger.Utils` | `JsonExtensions.Deserialize<T>(...)` | `JsonSerializer.Deserialize<T>(...)` | .NET BCL | 包装方法没有增加反序列化能力，且无法保证 Native AOT 兼容性。 |
| `Linger.Utils` | `JsonObjectConverter` | 使用 `JsonElement`、`JsonNode` 或强类型模型。 | .NET BCL | 混合 CLR 基元与 JSON DOM 的结果难以预期，且转换器无法保证 Native AOT 兼容性。 |
| `Linger.Utils` | `JsonDefaults`、`DateTimeConverter`、`DateTimeNullConverter`、`DataTableJsonConverter`、`DataSetConverter` 和 `JsonStringConverter` | 相同 API | `Linger.Json` | 添加 `Linger.Json` 引用；公共命名空间和 API 名称不变。 |
| `Linger.Utils` | `string.ToDataTable()`、`DataTable.ToJsonString()` 和 `JsonElement.JsonElementToDataTable()` | 相同 API | `Linger.Json` | 添加 `Linger.Json` 引用；这些 API 为 JSON 专用功能，不再使 `Linger.Utils` 带入 JSON 依赖。 |
| `Linger.Utils` | `ObjectExtensions.ForIn` | `ForEachProperty` | `Linger.Reflection` | 需要引用 `Linger.Reflection`；替代方法具有相同的属性遍历意图，名称更明确。 |
| `Linger.Utils` | `TypeExtensions.AttrValues<T>` | `AttrPropValues<T>` | `Linger.Reflection` | 需要引用 `Linger.Reflection`；`AttrValues<T>` 只是一个别名。 |
| `Linger.Utils` | `IQueryable.OrderByIf<T, TQueryable>` | `IQueryable.OrderByIf<T>(bool, string)` | `Linger.Reflection` | 需要引用 `Linger.Reflection` 并使用 `IQueryable<T>` 重载。 |
| `Linger.Utils` | `DecimalExtensions.ToRounding` | `Round` | `Linger.Utils` | 两者均使用库中约定的 decimal 舍入行为。 |
| `Linger.Utils` | `byte[].ToImageBase64String` | `ToImageDataUri(mediaType)` | `Linger.Utils` | 显式指定真实的图片媒体类型。 |
| `Linger.Utils` | `ArrayExtensions.ForEach<T>(T[], Action<T>)` | `Array.ForEach(array, action)` 或 `IEnumerable<T>.ForEach(action)` | .NET BCL / `Linger.Utils` | 根据集合类型选择数组 API 或当前维护的可枚举扩展。 |
| `Linger.Utils` | `ArrayExtensions.Insert<T>(T[], T)` | `Add<T>(T[], T)` | `Linger.Utils` | `Insert` 仅在数组末尾追加元素，且不支持指定插入索引。 |
| `Linger.Utils` | `DateTimeExtensions.FirstDayOfMonth` | `StartOfMonth` | `Linger.Utils` | `FirstDayOfMonth` 是完全别名。 |
| `Linger.Utils` | `string[].ToEnumerable` | 直接使用数组，或使用 `value ?? Array.Empty<string>()` | .NET BCL | 数组已经实现 `IEnumerable<string>`。 |
| `Linger.Utils` | `string[].ToList` 和 `ToListOrEmpty` | `new List<string>(value ?? Array.Empty<string>())` | .NET BCL | 确定数组非空时可使用 `Enumerable.ToList()`。 |
| `Linger.Utils` | `string.ToSplitList(char)` | `SplitToList(char)` | `Linger.Utils` | 正则表达式重载 `ToSplitList(string)` 仍然保留。 |
| `Linger.Utils` | `string.ToSplitArray(char)` | `SplitToArray(char)` | `Linger.Utils` | 使用字面量字符作为分隔符。 |
| `Linger.Utils` | `string.ToSplitArrayByCrlf` | `SplitToArray(Environment.NewLine)` | `Linger.Utils` | 显式指定换行分隔符。 |
| `Linger.Utils` | `string.RemoveLastChar(string)` | `RemoveLastChar(char)` 或 `RemoveSuffixOnce(string, StringComparison)` | `Linger.Utils` | 根据需求选择单字符删除或精确后缀删除。 |
| `Linger.Utils` | `PathExtensions.IsStrictAbsolutePath` | `Path.IsPathFullyQualified` | .NET BCL | UNC 路径策略应由调用方明确处理。 |
| `Linger.Utils` | `PathExtensions.ToFullPath` | `Path.GetFullPath(path)` 或 `Path.GetFullPath(path, basePath)` | .NET BCL | 末尾分隔符策略由调用方处理；netstandard2.0 请改用 `Path.GetFullPath(Path.Combine(basePath, path))`。 |
| `Linger.Utils` | `PathExtensions.GetRelativePath` | `Path.GetRelativePath` | .NET BCL | 相同路径时 BCL 返回 `"."`，与原实现一致。 |
| `Linger.Utils` | `PathExtensions.GetParentDirectory(levels)` | 按层级调用 `Path.GetDirectoryName` | .NET BCL | BCL 到达根目录时返回 `null`，原实现返回根目录本身。 |
| `Linger.Utils` | `FileHelper.GetExistingFileInfo(...)` | `new FileInfo(path)` | .NET BCL / `Linger.Utils` | 仅在确实需要内容指纹时打开文件并调用 `ComputeHashMd5()`。 |
| `Linger.Utils` | `ExtendedFileInfo` | `UploadedInfo` 或业务自定义 DTO | `Linger.FileSystem` / 应用代码 | 上传结果使用 `UploadedInfo`；其他场景按业务元数据需求定义模型。 |
| `Linger.Utils` | `BaseFileInfo` | `UploadedInfo` 或业务自定义 DTO | `Linger.FileSystem` / 应用代码 | 该通用基类没有独立行为，也没有实际的多态用途。 |
| `Linger.Utils` | `int.ToFileSizeBytesString` | `FormatFileSize` | `Linger.Utils` | 新格式与其他文件大小 API 保持一致。 |
| `Linger.Utils` | `FileInfoExtensions.Delete(IEnumerable<FileInfo>)` | `Delete(files, consolidateExceptions)` | `Linger.Utils` | 传入 `false` 保留遇错即停行为，传入 `true` 汇总符合条件的异常。 |
| `Linger.Utils` | `FileInfoExtensions.GetVersionInfo` | `FileVersionInfo.GetVersionInfo(fileInfo.FullName)` | .NET BCL | 平台兼容策略由调用方处理。 |
| `Linger.Utils` | `string.GetFileVersion` | `new FileInfo(filePath).GetFileVersion()` | `Linger.Utils` | 替代方法会校验文件路径以及文件是否存在。 |
| `Linger.Utils` | `string.GetFilePath` | `Path.GetDirectoryName(path)` | .NET BCL | 仅在调用方确实需要时追加目录分隔符。 |
| `Linger.Utils` | `FileInfoExtensions.FileSize` | `GetFileSizeFormatted` | `Linger.Utils` | 文件路径和 `FileInfo` 均有对应重载。 |
| `Linger.Utils` | `GetFileNameNoExtension` | `Path.GetFileNameWithoutExtension` | .NET BCL | `FileInfo` 输入应使用 `fileInfo.Name`。 |
| `Linger.Utils` | `GetExtensionNotDotString` | `Path.GetExtension(path).TrimStart('.')` | .NET BCL | 直接使用平台路径 API。 |
| `Linger.Utils` | `FileHelper.GetLineCount` | `File.ReadLines(path).Count()` | .NET BCL | 需要继续处理文件内容时，建议使用专用的流式读取逻辑。 |
| `Linger.Utils` | `FileHelper.GetFileSize` | `filePath.GetFileSize()` | `Linger.Utils` | 使用当前维护的文件扩展 API。 |
| `Linger.Utils` | `FileHelper.GetDirectories` / `GetFileNames` 的布尔参数重载 | 接收 `SearchOption` 的重载 | `Linger.Utils` | 显式使用 `TopDirectoryOnly` 或 `AllDirectories`。 |
| `Linger.Utils` | `FileHelper.CreateDirectoryIfNotExists` | `Directory.CreateDirectory` | .NET BCL | `Directory.CreateDirectory` 本身已经具备幂等性。 |
| `Linger.Utils` | `double.Days/Hours/Minutes/Seconds/Milliseconds` | `TimeSpan.FromDays/FromHours/FromMinutes/FromSeconds/FromMilliseconds` | .NET BCL | 扩展方法仅转发到对应的 BCL 工厂方法。 |
| `Linger.Utils` | `DateTime.DayInYear` | `DateTime.DayOfYear` | .NET BCL | 原方法直接返回 `DayOfYear`。 |
| `Linger.Utils` | `DateTime.IsBefore(other)` / `IsAfter(other)` | `date < other` / `date > other` | .NET BCL | 原方法仅比较 `DateTime.CompareTo` 的结果。 |
| `string.IsGuid()` | `Guid.TryParse(value, out _)` | .NET BCL | 原方法仅转发到 `Guid.TryParse`；带格式的 `IsGuid(value, format)` 仍保留。 |
| `OSPlatformHelper.GetOSVersion()` | `Environment.OSVersion.Version` | .NET BCL | 原方法仅转发到该属性。 |
| `value.NotIn(values)` | `!value.In(values)` | `Linger.Utils` | 原方法仅对 `In` 的结果取反。 |
| `Linger.Utils` | `StreamExtensions.ToFile` / `ToFileAsync` | 按需调用 `Directory.CreateDirectory`，再用 `File.Create(path)` 打开目标并调用 `stream.CopyTo` / `CopyToAsync`；复制已有文件时使用 `File.Copy` | .NET BCL | 被删除的方法会在复制前把可定位流重置到开头，忽略调用方已读取的位置；原子写入、权限和符号链接等策略应由调用方决定。需要先写临时文件再替换的场景，请使用 `Linger.FileSystem` 的本地文件系统。 |

## 其他 Linger 包

> **专项迁移指南**：`Linger.DataAccess` 的破坏性变更详见 [Linger.DataAccess 迁移指南](../Linger.DataAccess/MIGRATION.zh-CN.md)；`Linger.Json` 的包拆分说明详见 [Linger.Json 迁移指南](../Linger.Json/MIGRATION.zh-CN.md)。

| 原包 | 已删除 API | 替代方式 | 替代项位置 | 说明 |
| --- | --- | --- | --- | --- |
| `Linger.Configuration` | `AppSettingsHelper.CovertToObject<T>` | `ConvertToObject<T>` | `Linger.Configuration` | 修正方法名称中的拼写错误。 |
| `Linger.AspNetCore.Jwt.Contracts` | `IJwtService.TryRefreshTokenAsync` | `RefreshTokenResultAsync` | `Linger.AspNetCore.Jwt.Contracts` | 替代方法同时提供错误消息。 |
| `Linger.Email.AspNetCore` | `ConfigureEmail` / `ConfigureMailKit` | `AddEmailService` | `Linger.Email.AspNetCore` | 替代方法返回 `IServiceCollection`，可继续链式调用。 |
| `Linger.Email` | 单个 `Email` 实例复用 SMTP 连接 | 无 API 替代；高频发送请改用批处理或队列 | `Linger.Email` | `SendAsync` 现在会在每次调用时新建并关闭 SMTP 客户端，因此单个 `Email` 实例支持并发发送。请勿依赖连接复用。 |
| `Linger.Excel.Contracts` | `DataTableToFile` / `DataSetToFile` | `DataTableToExcel` / `DataSetToExcel` | `Linger.Excel.Contracts` | 替代方法名称与 Excel 导出操作一致。 |
| `Linger.Excel.Contracts` | `DataTableToExcelAsync` / `CollectionToExcelAsync` | `DataTableToExcel` / `CollectionToExcel` | `Linger.Excel.Contracts` | 提供方以同步方式序列化工作簿，已删除的 API 只是先将完整工作簿缓冲到内存，再异步复制到文件。文件导出现在直接写入目标流。 |
| `Linger.Excel.Contracts` | `ExcelExtensions.DataTableToFileAsync` / `ListToFileAsync` | `IExcel<TWorksheet>.DataTableToExcel` / `CollectionToExcel` 回调重载 | `Linger.Excel.Contracts` | 保留提供方特定回调能力，同时将完成的工作簿直接写入目标文件。 |
| `Linger.Excel.Contracts` | 自定义 `IExcel<TWorksheet>` 实现 / `AbstractExcelService<TWorkbook, TWorksheet>` 派生类 | 实现新增的回调式 `DataTableToExcel(...)` 和 `CollectionToExcel(...)` 成员，或改为继承 `ExcelBase<TWorkbook, TWorksheet>` | `Linger.Excel.Contracts` | 这些成员现为接口和抽象基类的必需成员；直接自定义实现必须补齐它们才能编译。 |
| `Linger.Excel.Contracts` | `ExcelBase<TWorkbook, TWorksheet>.SaveWorkbookToStream(TWorkbook)` | `WriteWorkbook(TWorkbook, Stream)` | `Linger.Excel.Contracts` | 自定义提供方应同步写入传入流，避免文件导出必须分配完整 `MemoryStream`。 |
| `Linger.Excel.Contracts` | 接收 `Func<DataRow, T>` 的 Excel 导入扩展 | 接收 `Func<ExcelRow, T>` 的 `IExcelService.ExcelToList[Async]` / `StreamToList[Async]` | `Linger.Excel.Contracts` | 替代方法直接映射工作表行，不再创建中间 `DataTable`。可使用 `ExcelRow.Get<T>(columnName)` 进行强类型访问。 |
| `Linger.Excel.Contracts` | 接收 `Func<T>` 和 `columnSetters` 的 Excel 导入扩展 | 接收 `Func<ExcelRow, T>` 的 `IExcelService.ExcelToList[Async]` / `StreamToList[Async]` | `Linger.Excel.Contracts` | 在同一个映射委托中创建并填充目标对象。已经持有 `DataTable` 的调用方仍可使用通用工厂/setter 重载。 |
| `Linger.Excel.Contracts` | 自定义 `IExcelService` 实现 | 实现接收 `ExcelExportColumn<T>` 的集合导出重载 | `Linger.Excel.Contracts` | 显式列导出现在是正式服务契约，并直接写入工作表，不再构造中间 `DataTable`。 |
| `Linger.Excel.Contracts` | `ExcelOptions.ParallelProcessingThreshold`、`UseBatchWrite` 和 `BatchSize` | 删除这些配置 | `Linger.Excel.Contracts` | 旧批处理路径仅将取值并行复制到临时数组，工作表写入仍是串行操作。现在提供方统一使用直接顺序写入路径，避免线程调度和额外分配。 |
| `Linger.Results` | `ExecuteResult`、`ExecuteResult<T>` 和 `ResultCompat` | `Result` / `Result<T>` | `Linger.Results` | 使用新结果类型，移除旧类型及转换帮助方法。 |
| `Linger.Results` | `ErrorObj` 和 `ToErrorObj` | `Error` 以及由调用方维护的错误集合 | `Linger.Results` / 应用代码 | 旧的聚合对象没有一对一替代。 |
| `Linger.Results` | `ResultExtensions.Try` / `TryAsync` | 在调用边界捕获可转换为领域错误的明确异常 | 应用代码 | 通用结果库不再捕获所有异常；未预期异常和取消异常应自然传播。 |
| `Linger.Results.AspNetCore` | `ToProblemDetails()` / `ToProblemDetails<T>()` | `ToActionResult()` / `ToActionResult<T>()` | `Linger.Results.AspNetCore` | `ToActionResult` 的失败响应已统一为 `ProblemDetails`；可继续通过 `failureStatusCode` 指定失败状态码。 |
| `Linger.Results` | 在子类中设置 `Result.Status` / `Result.Errors` | 使用 `Success`、`Failure` 或 `NotFound` 工厂方法创建结果 | `Linger.Results` | 结果状态和错误集合现为只读快照。依赖 `protected set` 的自定义子类需要改用工厂方法或组合方式。 |
| `Linger.HttpClient.Contracts` | `HttpClientBase` | 实现包含 `SendAsync` 的 `IHttpClient`；需要自定义标准实现时继承 `StandardHttpClient` | `Linger.HttpClient.Contracts` / `Linger.HttpClient.Standard` | 契约包不再包含序列化、错误解析和文件传输实现。`Contracts` 与 `Standard` 仍是独立包。 |
| `Linger.HttpClient.Contracts` | `HttpMethodEnum` | `System.Net.Http.HttpMethod` | .NET BCL | 支持 `PATCH`、`HEAD`、`OPTIONS` 和自定义 HTTP 方法，不再维护受限枚举。 |
| `Linger.HttpClient.Contracts` | `HttpResponseMode` / `CallApiWithMode<T>` | 类型化响应使用 `CallApi<T>`；文件下载使用 `DownloadToFileAsync` | `Linger.HttpClient.Contracts` | 响应缓冲和资源所有权由具体操作确定，不再通过独立模式参数控制。 |
| `Linger.HttpClient.Contracts` | `CallApi<T>(url, queryParams, timeout, ...)` GET 重载 | `GetAsync<T>(url, queryParams, headers, cancellationToken)` | `Linger.HttpClient.Contracts` | GET 便利调用移动到扩展方法；`CallApi<T>` 现在必须接收 `HttpMethod`。 |
| `Linger.HttpClient.Contracts` | 各调用方法中的 `int? timeout` 参数 | 单次 GET 使用 `GetWithTimeoutAsync<T>`；其他请求使用带 `CancelAfter` 的调用方 `CancellationTokenSource` | `Linger.HttpClient.Contracts` / .NET BCL | 超时时间改用 `TimeSpan` 表达。单次 GET 超时返回失败结果，用户取消继续通过 `OperationCanceledException` 传播。 |
| `Linger.HttpClient.Contracts` | `SetToken`、`AddHeader` 和可变 `Options` | 通过 `headers` 参数传入动态请求头；固定设置使用 `AddHttpClient` 配置 | `Linger.HttpClient.Contracts` / .NET DI | 动态认证信息按请求隔离，避免共享客户端并发请求相互覆盖。 |
| `Linger.HttpClient.Contracts` | `CallApi<T>` 的表单和 `HttpContent` 专用重载 | 使用统一的 `CallApi<T>(..., HttpMethod, requestBody, ...)` | `Linger.HttpClient.Contracts` | `IDictionary<string, string>` 仍按表单发送，`HttpContent` 仍直接发送；请求结束时客户端负责释放内容。 |
| `Linger.HttpClient.Standard` | 非泛型 `CallApi(...)` | 使用非泛型 `PostAsync`、`PutAsync` 或 `DeleteAsync` 扩展 | `Linger.HttpClient.Contracts` | 无返回值调用不再由具体实现额外公开一套重载。 |
| `Linger.HttpClient.Contracts` | 接收 `byte[] fileData` 的文件上传重载 | `UploadFileAsync<T>(..., Stream fileStream, ...)` | `Linger.HttpClient.Contracts` | 上传使用 `StreamContent`，请求完成后会释放传入的流。 |
| `Linger.HttpClient.Contracts` | `DownloadStreamAsync`、`CallApi<Stream>` 和 `CallApi<HttpResponseMessage>` | 文件直接使用 `DownloadToFileAsync`；原始响应、SSE 和长连接使用 `SendAsync` | `Linger.HttpClient.Contracts` | 类型化调用不再根据泛型类型改变资源所有权。`SendAsync` 明确要求调用方释放返回的 `HttpResponseMessage`。 |
| `Linger.HttpClient.Contracts` | `CompressionHelper` / `MultipartHelper` | 通过 `HttpClientHandler.AutomaticDecompression` 配置压缩；上传使用 `UploadFileAsync` 或 BCL `MultipartFormDataContent` | .NET BCL / `Linger.HttpClient.Contracts` | 删除契约包中的具体实现 Helper。 |
| `Linger.HttpClient.Contracts` | `ProblemDetailsWithErrors.Status` 的不可空 `int` | 可空 `int?` 属性 | `Linger.HttpClient.Contracts` | RFC 7807 的 `status` 字段可以省略；读取方应处理 `null`。 |
| `Linger.HttpClient.Standard` | 接收 `HttpClientOptions` 的构造函数和 `Create(...)` | 简单场景使用 `StandardHttpClient(string, ILogger<StandardHttpClient>?)`；高级配置注入 `StandardHttpClient(HttpClient, ILogger<StandardHttpClient>?)` | `Linger.HttpClient.Standard` | URL 模式由客户端管理底层资源；Handler、证书、代理等高级设置仍由调用方配置。 |
| `Linger.AspNetCore.Jwt.Contracts` | `IJwtService.CreateTokenAsync(string)` | `CreateTokenAsync(string, CancellationToken)` | `Linger.AspNetCore.Jwt.Contracts` | 签发操作现在支持端到端取消。可选参数保留了源代码调用形式。 |
| `Linger.AspNetCore.Jwt.Contracts` | `IRefreshableJwtService.RefreshTokenAsync(Token)` 及对应扩展 | 接收 `CancellationToken` 的重载 | `Linger.AspNetCore.Jwt.Contracts` | 刷新操作传播调用方取消；`RefreshTokenResultAsync` 不再吞掉取消和未知异常。 |
| `Linger.AspNetCore.Jwt` | `JwtService.GetClaimsAsync(string)` | `GetClaimsAsync(string, CancellationToken)` | `Linger.AspNetCore.Jwt` | 自定义 Claims 查询现在可响应调用方取消；派生类需要更新重写签名并向下游异步调用传递令牌。 |
| `Linger.AspNetCore.Jwt` | `JwtServiceWithRefresh.GetExistRefreshTokenAsync` / `HandleRefreshToken` | `StoreRefreshTokenAsync` / `TryRotateRefreshTokenAsync` | `Linger.AspNetCore.Jwt` | 刷新轮换改为存储层原子比较并替换，防止并发请求重复使用同一个旧令牌。现有派生类必须迁移到新钩子。 |
| `Linger.AspNetCore.Jwt` | `JwtOption.EnableRefreshToken` 配置示例 | 删除该配置；通过注册 `IRefreshableJwtService` 启用刷新 | `Linger.AspNetCore.Jwt` | 该属性从未存在于实际选项类型，刷新能力由服务实现决定。 |
| `Linger.FileSystem` | 本地 `FileExistsAsync` / `DirectoryExistsAsync` | `FileExists` / `DirectoryExists` | `Linger.FileSystem.Local` | 本地元数据查询基于同步 BCL API，不再包装为伪异步。远程签名不变。 |
| `Linger.FileSystem` | 本地 `CreateDirectoryIfNotExistsAsync` / `DeleteFileIfExistsAsync` | `CreateDirectoryIfNotExists` / `DeleteFileIfExists` | `Linger.FileSystem.Local` | 本地目录和文件变更同步完成。 |
| `Linger.FileSystem` | 本地 `OpenReadAsync` / `OpenWriteAsync` / `GetReaderAsync` / `GetWriterAsync` | `OpenRead` / `OpenWrite` / `GetReader` / `GetWriter` | `Linger.FileSystem.Local` | 创建本地流是同步操作；返回的文件流仍支持真正的异步内容读写。 |
| `Linger.FileSystem` | 本地 `GetFileSizeAsync` / `DeleteAsync` | `GetFileSize` / `Delete` | `Linger.FileSystem.Local` | 本地元数据和删除不再返回已完成任务。 |
| `Linger.FileSystem` | `IFileSystem` | `IFileTransfer` | `Linger.FileSystem` | 共享契约改为直接表达其真实职责：异步文件内容传输。这是破坏源代码兼容性的接口重命名。 |
| `Linger.FileSystem` | `IFileSystemOperations` | 远程操作使用 `IRemoteFileSystem`；本地操作使用 `ILocalFileSystem` | `Linger.FileSystem` | 已删除无独立职责的中间接口。远程异步能力直接归入 `IRemoteFileSystem`；本地元数据和流工厂保持同步。 |
| `Linger.FileSystem` | `ILocalFileSystem.Exists()` / `ExistsAsync()` | `DirectoryExists(fileSystem.RootDirectoryPath)` | `Linger.FileSystem.Local` | 使用本地同步目录存在性 API。`LocalFileSystem` 还会在构造时创建配置的根目录。 |
| `Linger.FileSystem` | `ILocalFileSystem.CreateIfNotExists()` / `CreateIfNotExistsAsync()` | `CreateDirectoryIfNotExists(fileSystem.RootDirectoryPath)` | `Linger.FileSystem.Local` | 使用本地同步目录创建 API。 |
| `Linger.FileSystem` | `IFileSystemOperations.IsDirectoryAsync(path)` | `DirectoryExistsAsync(path)` | `Linger.FileSystem` | 被删除的方法是完全别名。 |
| `Linger.FileSystem` | `IBatchFileSystemOperations` | `ILocalBatchFileSystemOperations` | `Linger.FileSystem` | 批量操作仅由本地文件系统提供，接口名现在明确其能力边界。 |
| `Linger.FileSystem` | `IBatchFileSystemOperations.ListFilesAsync(...)` / `ListDirectoriesAsync(...)` | `ILocalBatchFileSystemOperations.ListFiles(...)` / `ListDirectories(...)` | `Linger.FileSystem` | 本地目录枚举基于同步 BCL API，不再包装为伪异步，也不再接收无实际取消能力的 `CancellationToken`；FTP/SFTP 继续通过 `IRemoteFileSystem` 使用真正的异步列表 API。 |
| `Linger.FileSystem` | `ILocalBatchFileSystemOperations.DeleteFilesAsync(...)` | `DeleteFiles(...)` | `Linger.FileSystem` | `File.Delete` 是同步操作。批量删除现在在调用线程上顺序执行，不再通过异步批处理 worker 返回已完成任务；取消会在文件之间检查。 |
| `Linger.FileSystem` | `LocalFileSystemOptions.MaxDegreeOfParallelism` | 删除该配置 | `Linger.FileSystem` | 本地批量操作现在按输入顺序执行。上传和下载保留异步文件 I/O，但不再调度并发 worker；删除保持同步。 |
| `Linger.FileSystem.Ftp` / `Linger.FileSystem.Sftp` | 通过 `FtpFileSystem` / `SftpFileSystem` 具体类型调用 `ListFilesAsync(...)` / `ListDirectoriesAsync(...)` | 通过 `IRemoteFileSystem` 调用同签名方法 | `Linger.FileSystem` | 远程目录枚举能力现在由远程接口正式声明；原有具体类型调用无需修改。 |
| `Linger.FileSystem` | `UploadFilesAsync(..., remoteDirectory, ...)` / `DownloadFilesAsync(remoteFilePaths, ...)` | `UploadFilesAsync(..., destinationDirectory, ...)` / `DownloadFilesAsync(sourceFilePaths, ...)` | `Linger.FileSystem` | 参数含义原本就是本地根目录下的目标/源路径；使用命名参数的调用方需要更新参数名。 |
| `Linger.FileSystem` | 可在创建后重新赋值 `BatchOperationResult.SucceededFiles` / `FailedFiles` | 仅可在对象初始化期间赋值 | `Linger.FileSystem` | 集合属性由 `set` 改为 `init`，防止返回结果在创建后被替换。 |
| `Linger.FileSystem` | 派生类调用 `FileSystemBase.ExecuteBatchItemAsync(...)` | 在派生实现中直接执行并记录批量项结果 | `Linger.FileSystem` | 未使用的受保护辅助方法已删除；外部派生类如有调用，需要内联对应的异常和结果记录逻辑。 |
| `Linger.FileSystem` | `IRemoteFileSystem.ServerDetails()` | `IRemoteFileSystem.ServerDetails` | `Linger.FileSystem` | 服务器详情是缓存数据，现改为只读属性。 |
| `Linger.FileSystem` | `RemoteSystemSetting` | `FtpFileSystemOptions` / `SftpFileSystemOptions` | `Linger.FileSystem.Ftp` / `Linger.FileSystem.Sftp` | 根据协议选择专用选项类型。`Type` 属性已删除，协议由具体实现确定。 |
| `Linger.FileSystem.Ftp` | `UploadFileAsync(localPath, destinationDirectory, destinationFileName, ...)` | `UploadFileAsync(localPath, destinationFilePath, ...)` | `Linger.FileSystem.Ftp` | 调用上传 API 前先构造完整目标路径。 |
| `Linger.FileSystem.Ftp` | `ListDirectoryAsync(...)` | `ListFilesAsync(...)` / `ListDirectoriesAsync(...)` | `Linger.FileSystem.Ftp` | 使用与协议无关的列表 API，不再使用 FluentFTP 特有的对象类型筛选。 |
| `Linger.FileSystem.Sftp` | `UploadFileAsync(localPath, destinationDirectory, destinationFileName, ...)` | `UploadFileAsync(localPath, destinationFilePath, ...)` | `Linger.FileSystem.Sftp` | 调用上传 API 前先构造完整目标路径。 |
| `Linger.FileSystem.Sftp` | `Connect()` / `Disconnect()` | 无需显式调用；首次操作自动连接，实例释放使用 `using` | `Linger.FileSystem.Sftp` | SSH.NET 不提供真实异步断开能力，SFTP 不再暴露伪异步释放。 |
| `Linger.FileSystem` | `IRemoteFileSystem : IAsyncDisposable` | `IRemoteFileSystem : IDisposable`；具备真实异步断开能力的实现使用 `IAsyncRemoteFileSystem` | `Linger.FileSystem` | 拆分同步与异步释放能力，避免 SFTP 暴露伪异步契约。 |
| `Linger.FileSystem.Sftp` | `SetRootAsWorkingDirectoryAsync()` | `SetWorkingDirectoryAsync("/")` | `Linger.FileSystem.Sftp` | 被删除的方法只负责传入根路径。 |
| `Linger.Ldap.Novell` | `ConnectAsync(...)`、`Disconnect()`、`IsConnected()` 和 `IDisposable` | 无需替代，直接调用 `ILdapClient` 操作。 | `Linger.Ldap.Novell` | 每次操作现在会独立创建、绑定和释放连接，避免并发调用共享凭据或相互断开连接。 |
| `Linger.Ldap.Contracts` | `ILdap` | `ILdapClient` | `Linger.Ldap.Contracts` | 重命名以准确表达契约含义：连接目录服务器的客户端。 |
| `Linger.Ldap.Contracts` | `AdUserInfo` | `LdapUserInfo` | `Linger.Ldap.Contracts` | 该模型与提供者无关，并不局限于 Active Directory。 |
| `Linger.Ldap.ActiveDirectory` | `Ldap` | `AdLdapClient` | `Linger.Ldap.ActiveDirectory` | 原名称与 `Linger.Ldap` 命名空间冲突，且与 Novell 实现同名。 |
| `Linger.Ldap.ActiveDirectory` | `ILdapClient` 以及 `ValidateUserAsync` / `FindUserAsync` / `GetUsersAsync` / `SearchUsersByFilterAsync` / `UserExistsAsync` | `IActiveDirectoryClient` 以及 `ValidateUser` / `FindUser` / `GetUsers` / `SearchUsersByFilter` / `UserExists` | `Linger.Ldap.Contracts` | `System.DirectoryServices` 只提供同步目录操作；新公共契约直接表达真实执行模型，不再返回已完成任务。 |
| `Linger.Ldap.Contracts` | 查询返回 `Task<IEnumerable<LdapUserInfo>>` | `Task<IReadOnlyList<LdapUserInfo>>` | `Linger.Ldap.Contracts` | 提供者资源释放前会完成结果实体化，新契约直接表达这一行为。 |
| `Linger.Ldap.Contracts` | 使用分隔字符串表示 `ProxyAddresses` / `OtherTelephone` | `string[]?` 属性 | `Linger.Ldap.Contracts` | LDAP 多值属性不再依赖提供者特定的分隔符。 |
| `Linger.Ldap.Novell` | `Ldap` | `NovellLdapClient` | `Linger.Ldap.Novell` | 原名称与 `Linger.Ldap` 命名空间冲突，且与 Active Directory 实现同名。 |
| `Linger.Ldap.Novell` | `LdapEntry.ToAdUser()` | `LdapEntry.ToLdapUserInfo()` | `Linger.Ldap.Novell` | 与 `LdapUserInfo` 保持一致。 |
| `Linger.Excel.EPPlus` | `EPPlusExcel`、`ExcelWorksheetExtensions.TrimLastEmptyRows` / `IsLastRowEmpty` | 使用 `Linger.Excel.Npoi` 或 `Linger.Excel.ClosedXML` 提供者 | `Linger.Excel.Npoi` / `Linger.Excel.ClosedXML` | EPPlus 提供者已整体移除；其余提供者实现同一 `IExcelService` 契约，可直接替换。 |
| `Linger.SharedKernel` | `BaseSearchPageList` | `BaseSearchPagedList` | `Linger.SharedKernel` | 与 `BaseSearchPagedList` 内容等价的重复类型（继承 `BaseSearch`、实现 `IBaseSearchPagedList`），仅名称拼写不同。 |
| `Linger.Audit` | `IAuditUserProvider.UserName`；`GetUser()` 的 `string` 返回类型 | 实现 `GetUser()`，无可认证用户时返回 `null` | `Linger.Audit.Contracts` | 用户标识统一由 `GetUser()` 提供；返回类型改为 `string?`，接口实现者需要调整签名。 |
| `Linger.Audit` | `AuditTrailEntry.Changes` / `TempProperties` | `CurrentValuesSnapshot`，或自行对比 `OldValues` / `NewValues` | `Linger.EFCore.Audit` | 变更集合改为清晰的旧值/新值快照模型。 |
| `Linger.FileSystem` | `IRemoteFileSystem.IsConnected()` / `ConnectAsync()` / `DisconnectAsync()` | 无需显式调用；远程实现内部管理连接生命周期 | `Linger.FileSystem` | 连接管理移出共享接口；`FtpFileSystem` / `SftpFileSystem` 的对应方法改为内部使用。 |
| `Linger.Excel.Contracts` | `ExcelToDataSet(string, int, ...)`、`ExcelToDataSet(string, Func<string, int?>, ...)`、`StreamToDataSet(...)` 等旧重载 | `ExcelToDataSet(string, IEnumerable<string>? = null, int = 0, bool = false)` / `ExcelToDataSet(string, Func<string, int?>, IEnumerable<string>? = null, bool = false)` | `Linger.Excel.Contracts` | 表头行索引参数后移；`ExcelToDataSet(path, 1)` 这类位置参数调用需改为 `ExcelToDataSet(path, headerRowIndex: 1)` 或显式传入 `sheetNames`。 |
| `Linger.Excel.Contracts` | `ExcelToDataSetAsync` / `StreamToDataSetAsync` / `ExcelToDataTableAsync` / `StreamToDataTableAsync` | 同步方法 `ExcelToDataSet` / `StreamToDataSet` / `ExcelToDataTable` / `StreamToDataTable` | `Linger.Excel.Contracts` | 导入是同步解析，删除伪异步包装；调用方改用同步 API。 |
| `Linger.Excel.Contracts` | `IExcel<TWorksheet>.DataSetToExcel` / `DataTableToExcel` 的回调式参数顺序 | `DataSetToExcel(DataSet, string, Action<IWorksheetExportContext<TWorksheet>>, string defaultSheetName = ...)` / `DataTableToExcel(DataTable, string, Action<TWorksheet, DataColumnCollection, DataRowCollection>?, string sheetsName = ..., string title = "", Action<TWorksheet>? styleAction = null)` | `Linger.Excel.Contracts` | 回调参数提前到第三参；使用位置参数调用导出方法的调用方需要调整实参顺序。 |

## 没有一对一替代

| 原包 | 已删除 API | 迁移方式 | 替代项位置 | 删除原因 |
| --- | --- | --- | --- | --- |
| `Linger.Utils` | `AesEncrypt` | 使用 `AesEncryptAuthenticated`。已有的旧格式密文仍可通过 `AesDecrypt` 解密，该方法已标记过时，仅用于迁移旧密文。 | `Linger.Utils` | 未经认证的 AES-CBC 无法保护密文完整性。 |
| `Linger.Utils` | `GuidCode.GetInt32UniqueCode` / `GetInt64UniqueCode` | 使用 `Guid.NewGuid()`；在 .NET 9 或更高版本中，需要按时间排序时可考虑 `Guid.CreateVersion7()`。 | .NET BCL | 截断 GUID 无法保证唯一性。 |
| `Linger.Utils` | `object.IsNullOrEmpty` / `IsNotNullOrEmpty` | 根据类型使用 `string.IsNullOrEmpty`、集合数量判断或 `Guid?` 扩展方法。 | .NET BCL / `Linger.Utils` | 任意对象不存在统一、明确的“空”状态。 |
| `Linger.Utils` | `ToTarget<T>`、`TryToTarget<T>`、`ToTargetOrDefault<T>` 和 `ToTargetOrNull<T>` | 使用明确的 `ToInt`、`TryToDateTime`、`TryToGuid` 等转换 API；目标类型只能在运行时确定时，使用 `TypeConverter.TryConvert`。 | `Linger.Utils` | 泛型转换隐藏了支持范围和失败语义。 |
| `Linger.Utils` | `TypeConverter.ConvertTo`、`TryConvertTo` 和 `TryConvertKnownType` | 使用 `TypeConverter.TryConvert`。 | `Linger.Utils` | 保留的 API 具有明确且兼容 AOT 的标量类型支持边界。 |
| `Linger.Utils` | `ToTree` | 在调用方基于明确的节点模型、根节点规则、重复键策略和循环处理规则构建树。 | 应用代码 | 通用帮助方法隐藏了树构建所需的关键业务语义。 |
| `Linger.Utils` | `FileHelper.DeleteFolderFiles` | 在调用方显式组合所需的 `Directory` 和 `File` 操作。 | .NET BCL / 应用代码 | 按文件名递归删除的行为对于通用工具 API 过于隐式。 |
| `Linger.Utils` | `ExtensionMethodSetting` 中的默认值 | 显式配置 `Encoding`、`CultureInfo`、缓冲区大小和 `JsonSerializerOptions`。JSON 可使用 `JsonDefaults.CreateRequestOptions`、`CreateResponseOptions` 或 `ApplyDefaultConfiguration`。 | .NET BCL / `Linger.Json` | 进程级可变默认值会使行为难以推断。 |
| `Linger.Utils` | 其他 `DataContractJsonSerializer` 相关帮助方法 | 使用 `System.Text.Json.JsonSerializer`。 | .NET BCL | 项目统一采用 `System.Text.Json`。 |
| `Linger.Utils` | `DeserializeDynamicJsonObject` 和 `JsonTextAccessor` | 根据是否需要可变 JSON，使用 `JsonDocument`、`JsonElement` 或 `JsonNode`。 | .NET BCL | 动态 JSON 隐藏了数据结构和运行时失败方式。 |
| `Linger.Ldap.ActiveDirectory` | `AdLdapClient` 仅 Logger 的构造函数 | 当前 Windows 域使用无参构造；需要自定义 Logger 和显式配置时，通过 Options 注册 `LdapConfig`。 | `Linger.Ldap.ActiveDirectory` | 仅提供 Logger 无法表达连接和查询配置。 |
| `Linger.Ldap.ActiveDirectory` | `GetEntryByUsername` | 常规用户查询使用 `IActiveDirectoryClient.FindUser`；确需原生 ADSI 时由应用直接使用 `System.DirectoryServices`。 | `Linger.Ldap.ActiveDirectory` / 应用代码 | 返回提供者资源会把所有权和释放责任泄露到客户端契约之外。 |
| `Linger.Ldap.ActiveDirectory` | 面向 `UserPrincipal`、`DirectoryEntry` 和 `SearchResultCollection` 的公开映射扩展 | 使用 `IActiveDirectoryClient` 查询操作。 | `Linger.Ldap.Contracts` | 三套映射路径存在重复，并会返回不一致的账户安全信息。 |

## 行为变化

- **`Linger.AspNetCore.Jwt`**：`JwtOptions.Issuer` 和 `JwtOptions.Audience` 不再默认为 `http://localhost`，现在必须显式配置；签发、Bearer 认证和过期令牌刷新会使用同一套颁发者与受众验证规则。
- **`Linger.AspNetCore.Jwt`**：`JwtOptions.SecurityKey` 或 `SECRET` 环境变量提供的实际签名密钥必须至少包含 32 个 UTF-8 字节。无效配置会在 JWT 服务创建或 Bearer 认证注册时抛出异常。
- **`Linger.AspNetCore.Jwt`**：认证质询和禁止访问不再写入自定义中文 JSON，现使用 ASP.NET Core JwtBearer 的标准 `401 Unauthorized` 和 `403 Forbidden` 响应。依赖旧响应正文的客户端需要改为依据 HTTP 状态码处理。
- **`Linger.HttpClient`**：不再自动向每个 URL 添加 `culture` 查询参数。需要该约定时，请显式加入查询对象或使用 `DelegatingHandler`。
- **`Linger.HttpClient`**：用户主动取消现在抛出 `OperationCanceledException`，不再转换为失败的 `ApiResult`；`HttpClient.Timeout` 触发的超时仍返回失败结果。
- **`Linger.HttpClient`**：每个请求创建并释放自己的 `HttpRequestMessage` 和 `HttpResponseMessage`。传入的 `HttpContent` 及 `UploadFileAsync` 的文件流会在请求完成后释放。
- **`Linger.HttpClient`**：`ApiResult.IsSuccess` 现在要求状态码为 2xx，且不存在传输、反序列化或结构化错误。
- **`Linger.HttpClient`**：ProblemDetails 只有在媒体类型或标准字段能够确认时才会解析；旧版 `IEnumerable<Error>` 数组仍作为兼容回退。
- **`Linger.Utils` -> `Linger.Utils` / `Linger.Reflection`**：已删除的
  `DataTable.ToListAsync` 不执行异步 I/O。使用同步的 `ToList` 可以避免产生误导性的异步 API。
- **`Linger.Utils` -> `Linger.Reflection`**：字符串排序表达式只接受 `asc` 或 `desc`，忽略大小写。无效方向现在会抛出
  `ArgumentException`，不再被静默视为降序。
- **`Linger.Utils`**：`FileInfoExtensions.Delete` 不再提供默认异常处理策略。调用方必须明确选择
  遇错即停或汇总异常。
- **`Linger.Utils`**：`AesDecrypt` 已标记过时，因为它会静默回退到未认证的旧格式。解密
  `AesEncryptAuthenticated` 的结果请使用 `AesDecryptAuthenticated`；`AesDecrypt` 仅用于把旧密文重新加密。
- **`Linger.Utils`**：`RetryHelper` 不再把所有 `OperationCanceledException` 视为最终结果。只有调用方
  `cancellationToken` 的取消会立即传播；`HttpClient` 超时等其他取消交给 `shouldRetry` 判断。同步 `Execute`
  没有调用方令牌，所有异常都交给 `shouldRetry` 判断。
- **`Linger.Utils`**：`RetryOptions.Jitter` 现在在 `[延迟 × (1 − Jitter), 延迟 × (1 + Jitter)]` 内取值，并截断到
  `MaxDelayMilliseconds`。此前延迟可能为 0，也可能超过配置的上限。
- **`Linger.Utils`**：`IsEmail`、`IsMultipleEmail`、`IsDomainName` 和 `IsIpv4` 拒绝末尾带换行符的输入。
  `IsMultipleEmail` 接受超过四个字母的顶级域名；`IsIpv4` 在所有目标框架下都只接受 ASCII 数字。
- **`Linger.Utils`**：兼容 Polyfill 现在是 `internal`。早期预览版在 .NET Standard 2.0 和 .NET Framework 4.7.2
  上公开了它们，在 .NET 8.0 上还公开了 `Base64Url` 与 `Convert.ToHexStringLower`：包括
  `ArgumentNullException`、`ArgumentException`、`ArgumentOutOfRangeException` 的 `Throw*` 辅助方法、
  `MD5`/`SHA*` 的 `HashData`、`System.Buffers.Text.Base64Url`、可空性注解特性、`IsExternalInit`、
  `RequiredMemberAttribute` 和 `CallerArgumentExpressionAttribute`。通过引用 `Linger.Utils` 来使用它们的代码，
  在这些目标框架上必须自备 Polyfill。标注在 `Linger.Utils` API 上的 `[NotNullWhen]`、`required` 等特性仍然有效，
  因为编译器按名称匹配它们。其他 `Linger.*` 包通过共享源码各自编译 `internal` 副本，因此同样不再公开这些类型。
- **`Linger.Utils`**：`AesEncryptAuthenticated` 现在写入 `LNG4` 载荷，在受认证的头部记录 PBKDF2-HMAC-SHA256 的
  迭代次数（600,000）。`AesDecryptAuthenticated` 和 `AesDecrypt` 仍可读取 `LNG2`、`LNG3` 和旧格式密文，但更早的
  预览版无法读取 `LNG4` 密文。解密时头部的迭代次数必须在 100,000 到 10,000,000 之间，否则在派生密钥之前就抛出
  `CryptographicException`。更高的迭代次数在 .NET Framework 上很明显：每次调用的开销约为此前格式的 6 倍，在 .NET 8 及
  更高版本上不到一秒，在 .NET Framework 上随硬件不同常常需要数秒。
- **`Linger.Utils`**：.NET Standard 2.0 构建不再包含 `AesEncryptAuthenticated`、`AesDecryptAuthenticated` 和
  `AesDecrypt`。.NET Standard 2.0 在编译期没有 PBKDF2-HMAC-SHA256 API，此前用来补齐的反射查找和手写回退实现已被
  移除。基于 .NET Standard 2.0 资产编译的项目（例如以 .NET Standard 2.0 为目标的类库，以及 .NET 6、.NET 7 应用）
  现在会编译失败。如需继续使用这些 API 或解密已有密文，请以 .NET 8 及更高版本或 .NET Framework 4.7.2 为目标框架。
- **`Linger.Utils`**：`DeleteBrackets` 现在会删除所有成对的括号（包括嵌套），并保留没有配对的括号。此前
  `"a(b(c)d)e"` 返回 `"a(be"`，`"a(b)c)d"` 返回 `"ad"`；现在分别返回 `"ae"` 和 `"ac)d"`。不含嵌套或多余括号的输入不受影响。
- **`Linger.Utils`**：AES 辅助方法、`RetryHelper` 和 `TableRowTurnToColumn` 抛出的异常消息改为英文。此前按中文文本匹配的代码，
  应改为匹配新文本，更好的做法是匹配异常类型。
- **`Linger.Utils`**：`FileInfo.Rename`、`RenameFileWithoutExtension` 和 `ChangeExtension` 只接受纯文件名。名称为空或空白、
  为 `.` 或 `..`，或者包含目录、根路径时，现在抛出 `ArgumentException`；此前 `Rename("../x.txt")` 会把文件移出原目录。
- **`Linger.Utils`**：字符串和对象上的数值解析（`TryToInt`、`ToDecimal`、`TryToDouble` 及同一家族的其他方法）现在校验
  千分位。首组可以是 1 到 3 位，之后每组必须正好 3 位，所以 `"1,234"` 和 `"1,234.5"` 仍可解析；此前被解析成 314 和 15 的
  `"3,14"`、`"1,5"` 现在会失败。
- **`Linger.Utils`**：`object` 上的 `ToXxx`、`TryToXxx`、`ToXxxOrNull` 和 `ToXxxOrDefault` 遵循同一规则：`ToXxx` 返回
  `TryToXxx` 的结果，失败则抛出异常。所有整数类型和枚举按数值转换，`bool` 不转换为数字，其他类型按区域性无关的字符串转换。
  因此 `ToInt('A')` 抛出 `InvalidCastException`，不再返回 65；`ToInt(true)` 和 `ToDouble(true)` 抛出异常，不再返回 1；
  `ToFloat(1e39)` 抛出 `OverflowException`，不再返回无穷大；`ToBool((ushort)5)` 和 `ToBool(DayOfWeek.Tuesday)` 抛出异常，
  不再返回 `true`；`ToIntOrNull(DayOfWeek.Monday)` 返回 1，不再返回 `null`。
- **`Linger.Utils`**：位于整数范围上沿的浮点输入会被拒绝。此前 `TryToInt(2147483648f)` 和
  `TryToLong(9223372036854775808d)` 会报告成功并返回饱和值。`TryToDecimal` 遇到等于 2^96 的 double 时不再抛出异常。
- **`Linger.Utils`**：`DataTable.Join` 在成对的键列数据类型不同（且都不是 `object`）时抛出 `ArgumentException`，不再静默返回
  零匹配；键列名包含逗号时也能正常使用。`ClearEmptyRow` 行为不变，文档现已写明它会原地修改表。
- **`Linger.Dapper`、`Linger.DataAccess.SqlServer`、`Linger.Excel.Contracts`、`Linger.FileSystem`、`Linger.FileSystem.Ftp`、
  `Linger.FileSystem.Sftp`、`Linger.Reflection`**：异常消息和文件操作结果中返回的错误消息改为英文。此前按中文文本匹配的代码需要更新。
- **`Linger.Excel.Contracts`**：Excel 导入 `DataTable` 时会推断每列的公共 CLR 类型，保留数值、布尔值和
  `DateTime` 等值，不再把所有非空单元格强制转换为 `string`；空列或混合类型列使用 `object`。需要文本时
  请显式调用 `Convert.ToString`。
- **`Linger.Json`**：`DataTableJsonConverter` 现在根据 `object` 列中每个值的运行时类型进行序列化，
  数值和布尔值会继续输出为 JSON 数值和布尔值。反序列化时，如果同一列包含不兼容的 JSON token
  类型，则使用 `object` 列并保留各 token 对应的 .NET 值类型。
- **`Linger.Audit`**：`CreationAuditEntity.CreationTime` 不再自动初始化为 `DateTimeOffset.Now`，创建实体时必须显式赋值；`CreatorId` 默认值由 `null!` 改为 `string.Empty`。

- **`Linger.Utils`**：`Truncate`、`Take`、`TakeLast` 保持 UTF-16 长度上限，但会舍弃跨越截断边界的代理对。
  `RemoveLastNewLine` 只移除一个末尾 CRLF、LF 或 CR 序列，不再移除全部末尾换行。
- **`Linger.Utils`**：`EnsureStartsWith`、`EnsureEndsWith`、`RemovePrefixAndSuffix` 的默认比较在各目标框架统一为
  `Ordinal`；需要文化相关比较时，请显式传入 `StringComparison`。
- **`Linger.Utils`**：`IsCombinationOfEnglishNumberSymbol` 的符号限定为 Unicode 标点和符号；其他语言的字母、
  空白、控制字符不再算作符号。邮箱校验支持本地部分的撇号。
- **`Linger.Utils`**：旧目标框架的 Base64Url 解码与 BCL 一样拒绝标准 Base64 的 `+`、`/`。
  仍接受填充和 ASCII 空格、制表符、CR、LF；计算填充前会忽略空白。
- **`Linger.Utils`**：`IsToday` 会先将 UTC 输入转换为本地日期；`GetDays` 按配置日历的年份和纪元计算，
  并支持公历最大年份；`GetDateDifference` 省略第二个日期时，为 UTC 输入使用当前 UTC 时间。
  `GetWeekCountOfYear` 按公历年份及文化周规则计算，排除属于下一年的 ISO 首周。
  `ToDateTimeOffset` 保留本地偏移导致 UTC 越界时的 BCL 范围校验。
- **`Linger.Utils`**：`DataTable` 的 `Sum`、`Combine`、`Join`、`Paging`、`ToList` 和 `TableRowTurnToColumn` 现在忽略
  `RowState` 为 `Deleted` 的行，源表的行状态保持不变；`ClearEmptyRow` 跳过这类行。`Sum` 在列不存在时抛出
  `ArgumentException`，空表也一样，此前空表返回 0。`ContainAllColumns` 在 `columnString` 为 `null` 时抛出
  `ArgumentNullException`，并在原始列名不存在时再按去除两端空白后的名称查找。
- **`Linger.Utils`**：`TableRowTurnToColumn` 的标题列名使用 `CultureInfo.InvariantCulture` 格式化，不再受当前区域性影响。
  空字符串标题生成 `EMPTY` 列，`null` 或 `DBNull` 标题生成 `NULL` 列；此前空标题的值会被静默丢弃。不同标题生成同名列时抛出
  `DuplicateNameException`。
- **`Linger.Utils`**：`FullJoin` 按 outer 序列的顺序输出，每个 outer 项之后紧跟其匹配的 inner 项；未匹配的 inner 项按原顺序追加在末尾；
  `null` 键之间互不匹配。此前按键分组输出。
- **`Linger.Utils`**：`List<string>.ToSeparatedString` 在 `singleQuoted` 为 `true` 时会把元素内部的单引号加倍。
  已经自行转义单引号的调用方会被重复转义；该方法不能代替数据库参数化查询。
- **`Linger.Utils`**：`ParameterList.Get<T>` 在值为 `null` 或不可赋值给 `T` 时抛出带键名的 `InvalidCastException`；
  此前引用类型的 `null` 值会返回 `null`。
- **`Linger.Utils`**：路径字符串规范化在所有平台都把 `/` 和 `\` 视为分隔符，因此 Unix 上的 `\` 也会被转换为 `/`。
  `FileHelper.Contains` 递归搜索时不再跟随目录符号链接和联接点，并跳过无法访问的子目录；此前只能经由链接到达的文件现在不会被找到。
  `FileHelper.CopyFile` 在目标路径没有文件名（例如以目录分隔符结尾）时抛出 `ArgumentException`。`FileHelper.GetDirectories` 传入
  `filter` 时返回枚举得到的路径，不再转换为 `DirectoryInfo.FullName`。`FileHelper.GetFileNames` 在 `containPath` 为 `true`、
  `containExtension` 为 `false` 时保留目录部分，此前只返回不含扩展名的文件名。
- **`Linger.Utils`**：`EnsureIsNotNull`、`EnsureIsNotNullOrEmpty` 和 `EnsureIsNotNullOrWhiteSpace` 省略 `paramName` 时，
  异常的 `ParamName` 取调用表达式文本；`EnsureFileExists` 和 `EnsureDirectoryExists` 在路径为 `null` 时保留传入的参数名。
- **`Linger.Utils`**：数组、`DataColumnCollection`、`DataRowCollection` 和 `DataTableCollection` 上的扩展方法对 `null` 目标或回调抛出
  `ArgumentNullException`；数组 `RemoveRange` 允许 `startIndex` 等于数组长度（返回副本）。`ICollection<T>.RemoveAll` 对 `IList<T>` 和
  `LinkedList<T>` 按位置或节点移除，`Equals` 相等的保留项不再被误删。`FileInfo.ChangeExtension` 传入空字符串时移除扩展名，
  此前会得到以点结尾的文件名。

## 示例

### 重试异步操作

```csharp
var result = await retryHelper.ExecuteAsync(
    async cancellationToken =>
    {
        return await client.GetStringAsync(uri, cancellationToken);
    },
    shouldRetry: exception => exception is HttpRequestException or TimeoutException,
    cancellationToken: cancellationToken);
```

### DataTable 映射

```csharp
List<Person> people = table.ToList(row => new Person
{
    Id = row.Field<int>("Id"),
    Name = row.Field<string>("Name")
});
```

### HttpClient

注册方式改为配置并注入底层 `HttpClient`：

```csharp
services.AddHttpClient<IHttpClient, StandardHttpClient>(client =>
{
    client.BaseAddress = new Uri("https://api.example.com/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
```

无需自定义底层客户端时，可以直接传入基础地址；此模式应释放 `StandardHttpClient`：

```csharp
using var client = new StandardHttpClient("https://api.example.com/");
```

使用 Bearer 令牌的桌面客户端不要把认证头设成可访问任意绝对 URL 的 `HttpClient.DefaultRequestHeaders`。`BaseAddress` 不限制后续请求只能发往该地址。先由部署配置指定可信 HTTPS 来源，在实际发送前校验请求来源，再添加令牌；刷新客户端应有独立的来源约束，且不应自动跟随重定向。参见 [WinForms 示例](../../examples/Linger.HttpClient.WinForms/README.zh-CN.md)。

外部 `HttpClient` 模式应在应用生命周期内复用客户端，并由调用方在关闭时释放底层 `HttpClient`。多用户或令牌按请求变化时，在验证目标后按请求添加认证头。

HTTP 方法使用 BCL 类型，动态认证头按请求传入：

```csharp
var result = await httpClient.CallApi<User>(
    "users",
    HttpMethod.Post,
    requestBody: new CreateUserRequest("Ada"),
    headers: new Dictionary<string, string>
    {
        ["Authorization"] = $"Bearer {accessToken}"
    },
    cancellationToken: cancellationToken);
```

单次调用需要更短超时时间时，由调用方组合取消令牌：

```csharp
using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
timeoutSource.CancelAfter(TimeSpan.FromSeconds(5));

var result = await httpClient.GetAsync<User>(
    "users/42",
    cancellationToken: timeoutSource.Token);
```

文件上传改为流式 API：

```csharp
var fileStream = File.OpenRead("report.pdf");
var result = await httpClient.UploadFileAsync<UploadResponse>(
    "files",
    HttpMethod.Post,
    fileStream,
    "report.pdf",
    cancellationToken: cancellationToken);
```

`UploadFileAsync` 完成后会释放 `fileStream`。需要读取原始 `HttpResponseMessage`、SSE 或其他长连接协议时，请使用 `SendAsync`，并通过 `using` 释放返回的响应。

### 认证加密

```csharp
string ciphertext = plaintext.AesEncryptAuthenticated(key);
string plaintext = ciphertext.AesDecryptAuthenticated(key);
```

### 向上回溯多级目录

`GetParentDirectory(levels)` 到达文件系统根目录会停住，而 `Path.GetDirectoryName`
越过根目录后返回 `null`。因此直接链式调用 BCL 而不做判空，在 `levels` 超过实际
层级深度时会出错。需要显式夹取：

```csharp
static string GetAncestor(string path, int levels)
{
    var current = Path.GetFullPath(path);
    for (var i = 0; i < levels; i++)
    {
        var parent = Path.GetDirectoryName(current);
        if (parent is null) break;   // 已到根目录，停止
        current = parent;
    }
    return current;
}
```
