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

## Quick Start

```csharp
using JsoncMorph;

var jsonText = """
{
  // comment
  "data": 123
}
""";

var root = CstRootNode.Parse(jsonText);
var rootObj = root.ObjectValueOrSet();

rootObj.Set("data", new JsoncObject
{
    ["nested"] = true,
});
rootObj.Append("new_key", new JsoncArray { 456, 789, false });

Console.WriteLine(root.ToString());
// {
//   // comment
//   "data": {
//     "nested": true
//   },
//   "new_key": [456, 789, false]
// }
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

- **Root**: `Value`, `SetValue(...)`, `ObjectValue`, `ObjectValueOrCreate()`, `ObjectValueOrSet()`, `ArrayValue`, `ArrayValueOrCreate()`, `ArrayValueOrSet()`, `ClearChildren()`
- **Objects**: `Properties`, `Get(name)`, `GetOrAppend(name, value)`, `Append(name, value)`, `Insert(index, name, value)`, `Set(name, value)`, `Remove(name)`, `ObjectValue(name)`, `ObjectValueOrSet(name)`, `ArrayValue(name)`, `ArrayValueOrSet(name)`, `EnsureMultiline()`, `SortProperties()`
- **Properties**: `Name`, `DecodedName`, `Value`, `SetValue(value)`, `ObjectValueOrSet()`, `ArrayValueOrSet()`, `Remove()`
- **Arrays**: `Elements`, `Append(value)`, `Insert(index, value)`, `RemoveAt(index)`, `EnsureMultiline()`, `SortElements()`
- **Strings**: `DecodedValue`, `RawValue`, `SetValue(value)` (preserves single vs. double quote style and escapes properly)

## License

MIT
