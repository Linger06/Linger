# Linger

[English](README.md) | [中文](README.zh-CN.md)

**Linger is a comprehensive, modular .NET utility library collection designed to accelerate enterprise application development. It provides everything from core utilities and extension methods to advanced features like JWT authentication, data access layers, file system operations, and email services—all with strict type safety, high performance, and cross-platform support.**

[![NuGet](https://img.shields.io/nuget/v/Linger.Utils.svg)](https://www.nuget.org/packages/Linger.Utils/)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![.NET](https://img.shields.io/badge/.NET-11.0%20%7C%2010.0%20%7C%209.0%20%7C%208.0%20%7C%20Standard%202.0-512BD4)](https://dotnet.microsoft.com/)
[![Build Status](https://github.com/Linger06/Linger/actions/workflows/dotnet.yml/badge.svg)](https://github.com/Linger06/Linger/actions/workflows/dotnet.yml)

## Features

- 🚀 **High Performance** - Zero-overhead type conversions
- 🔒 **Type Safety** - Strict type safety principles
- 🔮 **.NET 11 Supported** - Polyfills are retained to provide backward compatibility for older target frameworks
- 📦 **Modular** - Install only what you need
- 🌐 **Cross-platform** - Supports .NET 11.0, 10.0, 9.0, 8.0, and Standard 2.0; .NET Framework 4.7.2 is supported by selected Windows-only components

## Upgrading to 2.0.0

If you use 1.x or a preview, start with the [2.0 migration guide](src/Linger/MIGRATION.md). JSON and reflection features now live in separate packages. Install `Linger.Json` and `Linger.Reflection` as needed, and review the data access, email, LDAP and SFTP configuration changes before deployment.

## Quick Start

```bash
# Core utilities
dotnet add package Linger.Utils

# JSON converters and DataTable JSON extensions
dotnet add package Linger.Json

# Result pattern
dotnet add package Linger.Results

# JWT authentication
dotnet add package Linger.AspNetCore.Jwt

# Data access
dotnet add package Linger.DataAccess.SqlServer
```

## Package Selection Guide

- Build common utilities and extension methods: install `Linger.Utils`
- Use `System.Text.Json` converters, `DataTable` JSON extensions, or `JsonDefaults`: install `Linger.Json`
- Need explicit success/failure return models in service boundaries: install `Linger.Results`
- Build ASP.NET Core token authentication: install `Linger.AspNetCore.Jwt`
- Access relational databases with provider abstraction: install one of
    `Linger.DataAccess.SqlServer`, `Linger.DataAccess.Oracle`, or `Linger.DataAccess.Sqlite`
- Use EF Core with extra helpers: install `Linger.EFCore`
- For local files, install `Linger.FileSystem`. For FTP or SFTP, install `Linger.FileSystem.Ftp` or `Linger.FileSystem.Sftp`, respectively.
- Export/import spreadsheets: install `Linger.Excel.Contracts` and exactly one provider package: `Linger.Excel.Npoi` or `Linger.Excel.ClosedXML`
- Integrate LDAP authentication: install `Linger.Ldap.ActiveDirectory` or `Linger.Ldap.Novell`

## Basic Usage

```csharp
using Linger.Extensions.Core;

// String conversion
int result = "123".ToIntOrDefault(0);

// Date operations
int age = birthDate.CalculateAge();

// Result pattern
public Result<User> GetUser(int id)
{
    var user = _repository.FindById(id);
    return user == null 
        ? Result<User>.NotFound($"User {id} not found")
        : Result<User>.Success(user);
}
```

## Core Packages

| Package | Description |
|---------|-------------|
| **Linger.Utils** | Core utilities with extension methods and helpers |
| **Linger.Json** | `System.Text.Json` converters, DataTable JSON extensions, and serializer options |
| **Linger.Results** | Functional result handling library |
| **Linger.AspNetCore.Jwt** | JWT authentication service |
| **Linger.DataAccess** + provider | Database abstraction with SQL Server, Oracle, and SQLite providers |
| **Linger.EFCore** | Entity Framework Core extensions |
| **Linger.FileSystem** + provider | File system contracts and local implementation, with separate FTP and SFTP providers |
| **Linger.Email** | Email sending functionality |
| **Linger.Excel.Contracts** + provider | Excel abstractions plus one concrete implementation (NPOI or ClosedXML) |
| **Linger.Dapper** | Dapper extensions |
| **Linger.Ldap.Contracts** + provider | LDAP contracts with Active Directory or Novell implementation |
| **Linger.Audit** | Audit primitives |
| **Linger.Background** | Background task support |
| **Linger.Configuration** | Configuration extensions |
| **Linger.HttpClient.Contracts** + **Linger.HttpClient.Standard** | HTTP client contracts and implementation |
| **Linger.Reflection** | Reflection, expression tree, and dynamic query utilities |
| **Linger.SharedKernel** | Shared domain components such as pagination and search models |

## Documentation

- [Linger.Utils Documentation](src/Linger/README.md)
- [Linger.Json Documentation](src/Linger.Json/README.md)
- [Linger.Results Documentation](src/Linger.Results/README.md)
- [Linger.AspNetCore.Jwt Documentation](src/Linger.AspNetCore.Jwt/README.md)
- [Linger.DataAccess Documentation](src/Linger.DataAccess/README.md)
- [Linger.EFCore Documentation](src/Linger.EFCore/README.md)
- [Linger.FileSystem Documentation](src/Linger.FileSystem/README.md)
- [Linger.Email Documentation](src/Linger.Email/README.md)
- [Linger.Excel Contracts Documentation](src/Linger.Excel.Contracts/README.md)
- [Linger.Excel NPOI Documentation](src/Linger.Excel.Npoi/README.md)
- [Linger.Excel ClosedXML Documentation](src/Linger.Excel.ClosedXML/README.md)
- [Linger.Dapper Documentation](src/Linger.Dapper/README.md)
- [Linger.Ldap.ActiveDirectory Documentation](src/Linger.Ldap.ActiveDirectory/README.md)
- [Linger.Ldap.Novell Documentation](src/Linger.Ldap.Novell/README.md)

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## License

This project is licensed under the MIT License.
