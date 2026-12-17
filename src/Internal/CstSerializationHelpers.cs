using System.Text;

namespace JsoncMorph.Internal;

internal static class CstSerializationHelpers
{
    public static JsoncValue? ToValue(CstNode node)
    {
        switch (node)
        {
            case CstRootNode root:
                return root.Value is { } rootVal ? ToValue(rootVal) : null;
            case CstObjectProp prop:
                return prop.Value is { } propVal ? ToValue(propVal) : null;
            case CstObject obj:
            {
                var result = new JsoncObject();
                var props = obj.Properties;
                for (var i = 0; i < props.Count; i++)
                {
                    var prop = props[i];
                    if (prop.DecodedName is { } name && prop.Value is { } valNode && ToValue(valNode) is { } val)
                    {
                        result.Add(name, val);
                    }
                }
                return result;
            }
            case CstArray arr:
            {
                var result = new JsoncArray();
                var elements = arr.Elements;
                for (var i = 0; i < elements.Count; i++)
                {
                    if (ToValue(elements[i]) is { } elemVal)
                    {
                        result.Add(elemVal);
                    }
                }
                return result;
            }
            case CstStringLit str:
                return str.TryGetDecodedValue(out var decoded) ? decoded : null;
            case CstNumberLit num:
                return JsoncValue.RawNumber(num.RawValue);
            case CstBooleanLit b:
                return b.Value;
            case CstNullKeyword:
                return JsoncValue.Null;
            default:
                return null;
        }
    }

    public static string ToStrictJson(CstNode node)
    {
        var sb = new StringBuilder();
        WriteStrictJson(node, sb);
        return sb.ToString();
    }

    private static bool WriteStrictJson(CstNode node, StringBuilder sb)
    {
        switch (node)
        {
            case CstRootNode root:
                return root.Value is { } rootVal && WriteStrictJson(rootVal, sb);
            case CstObjectProp prop:
                return prop.Value is { } propVal && WriteStrictJson(propVal, sb);
            case CstObject obj:
            {
                sb.Append('{');
                var props = obj.Properties;
                var wroteAny = false;
                for (var i = 0; i < props.Count; i++)
                {
                    var prop = props[i];
                    if (prop.DecodedName is not { } name || prop.Value is not { } valNode)
                    {
                        continue;
                    }

                    if (wroteAny)
                    {
                        sb.Append(',');
                    }
                    sb.Append(StringCodec.EncodeString(name, '"'));
                    sb.Append(':');
                    WriteStrictJson(valNode, sb);
                    wroteAny = true;
                }
                sb.Append('}');
                return true;
            }
            case CstArray arr:
            {
                sb.Append('[');
                var elements = arr.Elements;
                var wroteAny = false;
                for (var i = 0; i < elements.Count; i++)
                {
                    if (wroteAny)
                    {
                        sb.Append(',');
                    }
                    if (WriteStrictJson(elements[i], sb))
                    {
                        wroteAny = true;
                    }
                }
                sb.Append(']');
                return true;
            }
            case CstStringLit str:
                sb.Append(StringCodec.EncodeString(str.DecodedValue, '"'));
                return true;
            case CstNumberLit num:
                sb.Append(NumberCodec.ToStrictJsonNumber(num.RawValue));
                return true;
            case CstBooleanLit b:
                sb.Append(b.Value ? "true" : "false");
                return true;
            case CstNullKeyword:
                sb.Append("null");
                return true;
            default:
                return false;
        }
    }
}
