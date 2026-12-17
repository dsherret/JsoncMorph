# JsoncMorph

A zero-dependency C#/.NET library for parsing and mutating JSONC (JSON with comments and trailing commas) as a comment- and formatting-preserving Concrete Syntax Tree (CST), modeled on [dprint/jsonc-parser](https://github.com/dprint/jsonc-parser).

## Features

- **Lossless CST parsing**: Preserves every comment (`//` and `/* */`), whitespace run, indentation style, line ending (`\n`, `\r\n`, `\r`), string escape, number format, and trailing comma. `root.ToString()` on an unmodified document reproduces the original text character-for-character.
- **Formatting-preserving edits**: Inserting, appending, updating, removing, and sorting properties or array elements automatically maintains commas, indentation (spaces or tabs), newline style, trailing comma conventions, and neighboring comments.
- **Configurable syntax options**: Defaults to standard JSONC (comments and trailing commas enabled) with `ParseOptions` presets for strict JSON (`ParseOptions.Strict`) and loose/JSON5 syntax (`ParseOptions.Loose`), plus granular flags.
- **Zero runtime dependencies**: Multi-targets `netstandard2.0`, `net8.0`, and `net10.0`, with NativeAOT compatibility on `net8.0+`.

## Installation

```bash
dotnet add package JsoncMorph
```

## Example

```csharp
using JsoncMorph;

var root = CstRootNode.Parse("""
{
  // 1
  "data" /* 2 */: 123 // 3
} // 4
""");

// get the root object
var rootObj = root.ObjectValueOrSet();

// set its "data" property to have a new value
rootObj.Set("data", new JsoncObject
{
    ["nested"] = true,
});

// append a new key
rootObj.Append("new_key", new JsoncArray { 456, 789, false });

// inspect the output
Console.WriteLine(root.ToString());
// {
//   // 1
//   "data" /* 2 */: {
//     "nested": true
//   }, // 3
//   "new_key": [456, 789, false]
// } // 4
```

## Parse Options

```csharp
// Standard JSONC (default): comments and trailing commas enabled
var root = CstRootNode.Parse(text);

// Strict RFC 8259 JSON
var strict = CstRootNode.Parse(text, ParseOptions.Strict);

// Loose / JSON5-style (single quotes, unquoted keys, hex numbers, unary +, missing commas, etc.)
var loose = CstRootNode.Parse(text, ParseOptions.Loose);

// Custom options
var custom = CstRootNode.Parse(text, new ParseOptions
{
    AllowComments = true,
    AllowTrailingCommas = true,
    AllowSingleQuotedStrings = true,
});
```

Use `CstRootNode.TryParse` for non-throwing parsing:

```csharp
if (CstRootNode.TryParse(text, ParseOptions.Default, out var root, out var error))
{
    // use root
}
else
{
    Console.WriteLine($"Parse error at {error.Line}:{error.Column}: {error.Message}");
}
```

## Common Operations

- **Root**: `Value`, `SetValue(...)`, `ObjectValue`, `ObjectValueOrCreate()`, `ObjectValueOrSet()`, `ArrayValue`, `ArrayValueOrCreate()`, `ArrayValueOrSet()`, `ClearChildren()`, `ParseToValue(...)`, `Deserialize<T>(...)`
- **Objects**: `Properties`, `Get(name)`, `GetOrAppend(name, value)`, `Append(name, value)`, `Insert(index, name, value)`, `Set(name, value)`, `Remove(name)`, `ObjectValue(name)`, `ObjectValueOrSet(name)`, `ArrayValue(name)`, `ArrayValueOrSet(name)`, `EnsureMultiline()`, `SortProperties()`
- **Properties**: `Name`, `DecodedName`, `Value`, `SetValue(value)`, `ObjectValueOrSet()`, `ArrayValueOrSet()`, `Remove()`
- **Arrays**: `Elements`, `Append(value)`, `Insert(index, value)`, `RemoveAt(index)`, `EnsureMultiline()`, `SortElements()`
- **Strings**: `DecodedValue`, `RawValue`, `SetValue(value)` (preserves single vs. double quote style and escapes properly)
- **Values & JSON**: `ToValue()`, `ToStrictJson()`, and on `net8.0+`: `Deserialize<T>(...)`, `ToJsonNode(...)`, `ToJsonDocument(...)`

## Deserializing to C# Objects

On `net8.0+`, you can deserialize JSONC directly into C# classes or records using built-in `System.Text.Json` (including NativeAOT-compatible `JsonTypeInfo<T>` overloads), or parse to `JsonDocument` / `JsonNode`:

```csharp
using System.Text.Json;
using JsoncMorph;

record DatabaseConfig(string Host, int Port);

var config = CstRootNode.Deserialize<DatabaseConfig>(
    """
    {
      // database settings
      "host": "localhost",
      "port": 5432,
    }
    """,
    serializerOptions: new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

// or deserialize any sub-node from an existing CST
var root = CstRootNode.Parse(text);
var db = root.ObjectValue?.Get("database")?.Deserialize<DatabaseConfig>(serializerOptions);
```

For untyped access across all targets (including `netstandard2.0` and NativeAOT), use `ParseToValue` / `ToValue()` or `ToStrictJson()`:

```csharp
var value = CstRootNode.ParseToValue(text)!;
var host = value["host"].GetString();
var port = value["port"].GetInt32();

// normalize comments, trailing commas, and JSON5 extensions to strict RFC 8259 JSON
string strictJson = root.ToStrictJson();
```

## License

MIT
