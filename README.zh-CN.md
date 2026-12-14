# Linger

[English](README.md) | [中文](README.zh-CN.md)

**Linger 是一个全面、模块化的 .NET 工具库集合，旨在加速企业级应用开发。它提供了从核心工具类、扩展方法到高级功能（如 JWT 认证、数据访问层、文件系统操作、邮件服务）的完整解决方案，具有严格的类型安全、高性能和跨平台支持特性。**

[![NuGet](https://img.shields.io/nuget/v/Linger.Utils.svg)](https://www.nuget.org/packages/Linger.Utils/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-11.0%20%7C%2010.0%20%7C%209.0%20%7C%208.0%20%7C%20Standard%202.0-512BD4)](https://dotnet.microsoft.com/)
[![Build Status](https://github.com/Linger06/Linger/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Linger06/Linger/actions/workflows/dotnet.yml)

## 特性

- 🚀 **高性能** - 零开销类型转换
- 🔒 **类型安全** - 严格的类型安全原则
- 🔮 **支持 .NET 11** - 同时保留 Polyfills 以兼容旧目标框架
- 📦 **模块化** - 按需引入
- 🌐 **跨平台** - 支持 .NET 11.0、10.0、9.0、8.0、Standard 2.0；部分组件支持仅适用于 Windows 的 .NET Framework 4.7.2

## 升级到 2.0.0

从 1.x 或预览版升级时，请先阅读 [2.0 迁移指南](src/Linger/MIGRATION.zh-CN.md)。JSON 和反射功能已拆分为独立包，使用这些功能时请分别安装 `Linger.Json` 和 `Linger.Reflection`。部署前请核对数据访问、邮件、LDAP 和 SFTP 的配置变化。

## 快速开始

```bash
# 核心工具库
dotnet add package Linger.Utils

# JSON 转换器和 DataTable JSON 扩展
dotnet add package Linger.Json

# Result 模式库
dotnet add package Linger.Results

# JWT 认证
dotnet add package Linger.AspNetCore.Jwt

# 数据访问
dotnet add package Linger.DataAccess.SqlServer
```

## 包选择指南

- 构建通用工具与扩展方法：安装 `Linger.Utils`
- 使用 `System.Text.Json` 转换器、`DataTable` JSON 扩展或 `JsonDefaults`：安装 `Linger.Json`
- 在服务边界需要明确成功/失败返回模型：安装 `Linger.Results`
- 构建 ASP.NET Core Token 认证：安装 `Linger.AspNetCore.Jwt`
- 使用统一抽象访问关系型数据库：按数据库选择其一
    `Linger.DataAccess.SqlServer`、`Linger.DataAccess.Oracle`、`Linger.DataAccess.Sqlite`
- 使用 EF Core 并需要增强能力：安装 `Linger.EFCore`
- 处理本地文件：安装 `Linger.FileSystem`。使用 FTP 或 SFTP 时，分别安装 `Linger.FileSystem.Ftp` 或 `Linger.FileSystem.Sftp`。
- 导入导出 Excel：安装 `Linger.Excel.Contracts`，并按需选择 `Linger.Excel.Npoi` 或 `Linger.Excel.ClosedXML`
- 集成 LDAP 认证：安装 `Linger.Ldap.ActiveDirectory` 或 `Linger.Ldap.Novell`

## 基础用法

```csharp
using Linger.Extensions.Core;

// 字符串转换
int result = "123".ToIntOrDefault(0);

// 日期操作
int age = birthDate.CalculateAge();

// Result 模式
public Result<User> GetUser(int id)
{
    var user = _repository.FindById(id);
    return user == null 
        ? Result<User>.NotFound($"用户 {id} 不存在")
        : Result<User>.Success(user);
}
```

## 核心包

| 包名 | 描述 |
|------|------|
| **Linger.Utils** | 核心工具库，提供扩展方法和 Helper 类 |
| **Linger.Json** | `System.Text.Json` 转换器、DataTable JSON 扩展和序列化选项 |
| **Linger.Results** | 函数式结果处理库 |
| **Linger.AspNetCore.Jwt** | JWT 认证服务 |
| **Linger.DataAccess** + Provider | 数据库抽象层及 SQL Server、Oracle、SQLite Provider |
| **Linger.EFCore** | Entity Framework Core 扩展 |
| **Linger.FileSystem** + Provider | 文件系统契约与本地实现，另有 FTP 和 SFTP 实现包 |
| **Linger.Email** | 电子邮件发送功能 |
| **Linger.Excel.Contracts** + Provider | Excel 抽象与 NPOI、ClosedXML 实现 |
| **Linger.Dapper** | Dapper 扩展 |
| **Linger.Ldap.Contracts** + Provider | LDAP 契约及 Active Directory、Novell 实现 |
| **Linger.Audit** | 审计基础组件 |
| **Linger.Background** | 后台任务支持 |
| **Linger.Configuration** | 配置扩展 |
| **Linger.HttpClient.Contracts** + **Linger.HttpClient.Standard** | HTTP 客户端抽象与实现 |
| **Linger.Reflection** | 反射、表达式树和动态查询工具 |
| **Linger.SharedKernel** | 分页、搜索模型等共享领域组件 |

## 文档

- [Linger.Utils 文档](src/Linger/README.md)
- [Linger.Json 文档](src/Linger.Json/README.zh-CN.md)
- [Linger.Results 文档](src/Linger.Results/README.md)
- [Linger.AspNetCore.Jwt 文档](src/Linger.AspNetCore.Jwt/README.md)
- [Linger.DataAccess 文档](src/Linger.DataAccess/README.md)
- [Linger.EFCore 文档](src/Linger.EFCore/README.md)
- [Linger.FileSystem 文档](src/Linger.FileSystem/README.md)
- [Linger.Email 文档](src/Linger.Email/README.md)
- [Linger.Excel.Contracts 文档](src/Linger.Excel.Contracts/README.md)
- [Linger.Excel.Npoi 文档](src/Linger.Excel.Npoi/README.md)
- [Linger.Excel.ClosedXML 文档](src/Linger.Excel.ClosedXML/README.md)
- [Linger.Dapper 文档](src/Linger.Dapper/README.md)
- [Linger.Ldap.ActiveDirectory 文档](src/Linger.Ldap.ActiveDirectory/README.zh-CN.md)
- [Linger.Ldap.Novell 文档](src/Linger.Ldap.Novell/README.zh-CN.md)

## 贡献

欢迎贡献代码！请随时提交 Pull Request。

## 许可证

本项目采用 MIT 许可证。
