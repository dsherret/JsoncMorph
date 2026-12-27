using System.Text;

namespace JsoncMorph.Internal;

internal static class CstSerializationHelpers
{
    public static JsoncValue? ToValue(CstNode node)
    {
        node = UnwrapWrapperNode(node);
        if (TryConvertLeafToValue(node, out var leafValue))
        {
            return leafValue;
        }

        if (node is not (CstObject or CstArray))
        {
            return null;
        }

        var stack = new Stack<ToValueFrame>();
        stack.Push(CreateToValueFrame(node));

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsObject)
            {
                var obj = (CstObject)frame.Node;
                var pushedChild = false;
                while (frame.ChildIndex < obj._children.Count)
                {
                    var child = obj._children[frame.ChildIndex++];
                    if (child is not CstObjectProp prop)
                    {
                        continue;
                    }

                    if (prop.DecodedName is not { } name || prop.Value is not { } valNode)
                    {
                        continue;
                    }

                    if (TryConvertLeafToValue(valNode, out var val))
                    {
                        if (val is not null)
                        {
                            frame.ObjectResult!.Add(name, val);
                        }
                        continue;
                    }

                    if (valNode is CstObject or CstArray)
                    {
                        frame.PendingPropName = name;
                        stack.Push(frame);
                        stack.Push(CreateToValueFrame(valNode));
                        pushedChild = true;
                        break;
                    }
                }

                if (pushedChild)
                {
                    continue;
                }

                JsoncValue completed = frame.ObjectResult!;
                if (!DeliverCompletedValue(stack, completed))
                {
                    return completed;
                }
            }
            else
            {
                var arr = (CstArray)frame.Node;
                var pushedChild = false;
                while (frame.ChildIndex < arr._children.Count)
                {
                    var child = arr._children[frame.ChildIndex++];
                    if (child.IsTrivia || child.IsToken)
                    {
                        continue;
                    }

                    if (TryConvertLeafToValue(child, out var elemVal))
                    {
                        if (elemVal is null)
                        {
                            if (!TryRecoverEnclosingObject(stack))
                            {
                                return null;
                            }
                            pushedChild = true;
                            break;
                        }

                        frame.ArrayResult!.Add(elemVal);
                        continue;
                    }

                    if (child is CstObject or CstArray)
                    {
                        stack.Push(frame);
                        stack.Push(CreateToValueFrame(child));
                        pushedChild = true;
                        break;
                    }

                    // any non-convertible element invalidates the array conversion
                    if (!TryRecoverEnclosingObject(stack))
                    {
                        return null;
                    }
                    pushedChild = true;
                    break;
                }

                if (pushedChild)
                {
                    continue;
                }

                JsoncValue completed = frame.ArrayResult!;
                if (!DeliverCompletedValue(stack, completed))
                {
                    return completed;
                }
            }
        }

        return null;
    }

    public static string ToStrictJson(CstNode node)
    {
        var sb = new StringBuilder();
        return WriteStrictJson(node, sb) ? sb.ToString() : string.Empty;
    }

    private static bool WriteStrictJson(CstNode node, StringBuilder sb)
    {
        node = UnwrapWrapperNode(node);
        if (TryWriteLeafStrictJson(node, sb, out var leafOk))
        {
            return leafOk;
        }

        if (node is not (CstObject or CstArray))
        {
            return false;
        }

        var stack = new Stack<StrictJsonFrame>();
        PushStrictJsonContainer(stack, node, sb);

        while (stack.Count > 0)
        {
            var frame = stack.Pop();
            if (frame.IsObject)
            {
                var obj = (CstObject)frame.Node;
                var pushedChild = false;
                while (frame.ChildIndex < obj._children.Count)
                {
                    var child = obj._children[frame.ChildIndex++];
                    if (child is not CstObjectProp prop)
                    {
                        continue;
                    }

                    if (prop.Name is not { } nameNode || prop.Value is not { } valNode)
                    {
                        continue;
                    }

                    var startLen = sb.Length;
                    if (frame.WroteAny)
                    {
                        sb.Append(',');
                    }
                    if (!TryWritePropertyNameStrictJson(nameNode, sb))
                    {
                        sb.Length = startLen;
                        continue;
                    }
                    sb.Append(':');

                    if (TryWriteLeafStrictJson(valNode, sb, out var ok))
                    {
                        if (ok)
                        {
                            frame.WroteAny = true;
                        }
                        else
                        {
                            sb.Length = startLen;
                        }
                        continue;
                    }

                    if (valNode is CstObject or CstArray)
                    {
                        frame.PendingPropStartLen = startLen;
                        frame.PendingPropPrevWroteAny = frame.WroteAny;
                        frame.WroteAny = true;
                        stack.Push(frame);
                        PushStrictJsonContainer(stack, valNode, sb);
                        pushedChild = true;
                        break;
                    }

                    sb.Length = startLen;
                }

                if (!pushedChild)
                {
                    sb.Append('}');
                }
            }
            else
            {
                var arr = (CstArray)frame.Node;
                var pushedChild = false;
                while (frame.ChildIndex < arr._children.Count)
                {
                    var child = arr._children[frame.ChildIndex++];
                    if (child.IsTrivia || child.IsToken)
                    {
                        continue;
                    }

                    if (frame.WroteAny)
                    {
                        sb.Append(',');
                    }

                    if (TryWriteLeafStrictJson(child, sb, out var ok))
                    {
                        if (!ok)
                        {
                            if (!TryRecoverStrictJsonEnclosingObject(stack, sb))
                            {
                                return false;
                            }
                            pushedChild = true;
                            break;
                        }
                        frame.WroteAny = true;
                        continue;
                    }

                    if (child is CstObject or CstArray)
                    {
                        frame.WroteAny = true;
                        stack.Push(frame);
                        PushStrictJsonContainer(stack, child, sb);
                        pushedChild = true;
                        break;
                    }

                    if (!TryRecoverStrictJsonEnclosingObject(stack, sb))
                    {
                        return false;
                    }
                    pushedChild = true;
                    break;
                }

                if (!pushedChild)
                {
                    sb.Append(']');
                }
            }
        }

        return true;
    }

    private static CstNode UnwrapWrapperNode(CstNode node)
    {
        while (true)
        {
            if (node is CstRootNode root)
            {
                if (root.Value is { } rootVal)
                {
                    node = rootVal;
                    continue;
                }
                return node;
            }

            if (node is CstObjectProp prop)
            {
                if (prop.Value is { } propVal)
                {
                    node = propVal;
                    continue;
                }
                return node;
            }

            return node;
        }
    }

    private static bool TryConvertLeafToValue(CstNode node, out JsoncValue? value)
    {
        switch (node)
        {
            case CstStringLit str:
                value = str.TryGetDecodedValue(out var decoded) ? (JsoncValue)decoded! : null;
                return true;
            case CstNumberLit num:
                value = JsoncValue.RawNumber(num.RawValue);
                return true;
            case CstBooleanLit b:
                value = b.Value;
                return true;
            case CstNullKeyword:
                value = JsoncValue.Null;
                return true;
            default:
                value = null;
                return false;
        }
    }

    private static bool TryWriteLeafStrictJson(CstNode node, StringBuilder sb, out bool succeeded)
    {
        switch (node)
        {
            case CstStringLit str:
            {
                var slice = str.RawSlice;
                if (StringCodec.IsAlreadyEncodedDoubleQuotedString(slice.Source, slice.Start, slice.Length))
                {
                    slice.AppendTo(sb);
                    succeeded = true;
                }
                else if (str.TryGetDecodedValue(out var decoded))
                {
                    StringCodec.WriteEncodedString(sb, decoded!, '"');
                    succeeded = true;
                }
                else
                {
                    succeeded = false;
                }
                return true;
            }
            case CstNumberLit num:
            {
                var slice = num.RawSlice;
                if (NumberCodec.IsAlreadyStrictJsonNumber(slice.Source, slice.Start, slice.Length))
                {
                    slice.AppendTo(sb);
                }
                else
                {
                    sb.Append(NumberCodec.ToStrictJsonNumber(num.RawValue));
                }
                succeeded = true;
                return true;
            }
            case CstBooleanLit b:
                sb.Append(b.Value ? "true" : "false");
                succeeded = true;
                return true;
            case CstNullKeyword:
                sb.Append("null");
                succeeded = true;
                return true;
            default:
                succeeded = false;
                return false;
        }
    }

    private static bool TryWritePropertyNameStrictJson(CstLeafNode nameNode, StringBuilder sb)
    {
        switch (nameNode)
        {
            case CstStringLit str:
            {
                var slice = str.RawSlice;
                if (StringCodec.IsAlreadyEncodedDoubleQuotedString(slice.Source, slice.Start, slice.Length))
                {
                    slice.AppendTo(sb);
                    return true;
                }
                if (str.TryGetDecodedValue(out var decoded))
                {
                    StringCodec.WriteEncodedString(sb, decoded!, '"');
                    return true;
                }
                return false;
            }
            case CstWordLit word:
                StringCodec.WriteEncodedString(sb, word.RawValue, '"');
                return true;
            default:
                return false;
        }
    }

    private static ToValueFrame CreateToValueFrame(CstNode node) =>
        node is CstObject
            ? new ToValueFrame(node, isObject: true, new JsoncObject(), null)
            : new ToValueFrame(node, isObject: false, null, new JsoncArray());

    private static bool DeliverCompletedValue(Stack<ToValueFrame> stack, JsoncValue completed)
    {
        if (stack.Count == 0)
        {
            return false;
        }

        var parent = stack.Pop();
        if (parent.IsObject)
        {
            parent.ObjectResult!.Add(parent.PendingPropName!, completed);
            parent.PendingPropName = null;
        }
        else
        {
            parent.ArrayResult!.Add(completed);
        }

        stack.Push(parent);
        return true;
    }

    private static bool TryRecoverEnclosingObject(Stack<ToValueFrame> stack)
    {
        // when a nested array fails to convert inside an object property, skip that property;
        // when inside an array (or at the top level), propagate failure upward
        while (stack.Count > 0)
        {
            var parent = stack.Pop();
            if (parent.IsObject)
            {
                parent.PendingPropName = null;
                stack.Push(parent);
                return true;
            }
        }

        return false;
    }

    private static bool TryRecoverStrictJsonEnclosingObject(Stack<StrictJsonFrame> stack, StringBuilder sb)
    {
        while (stack.Count > 0)
        {
            var parent = stack.Pop();
            if (parent.IsObject)
            {
                sb.Length = parent.PendingPropStartLen;
                parent.WroteAny = parent.PendingPropPrevWroteAny;
                stack.Push(parent);
                return true;
            }
        }

        return false;
    }

    private static void PushStrictJsonContainer(Stack<StrictJsonFrame> stack, CstNode node, StringBuilder sb)
    {
        var isObject = node is CstObject;
        sb.Append(isObject ? '{' : '[');
        stack.Push(new StrictJsonFrame(node, isObject));
    }

    private struct ToValueFrame
    {
        public ToValueFrame(CstNode node, bool isObject, JsoncObject? objectResult, JsoncArray? arrayResult)
        {
            Node = node;
            IsObject = isObject;
            ObjectResult = objectResult;
            ArrayResult = arrayResult;
            ChildIndex = 0;
            PendingPropName = null;
        }

        public CstNode Node;
        public bool IsObject;
        public JsoncObject? ObjectResult;
        public JsoncArray? ArrayResult;
        public int ChildIndex;
        public string? PendingPropName;
    }

    private struct StrictJsonFrame
    {
        public StrictJsonFrame(CstNode node, bool isObject)
        {
            Node = node;
            IsObject = isObject;
            ChildIndex = 0;
            WroteAny = false;
            PendingPropStartLen = 0;
            PendingPropPrevWroteAny = false;
        }

        public CstNode Node;
        public bool IsObject;
        public int ChildIndex;
        public bool WroteAny;
        public int PendingPropStartLen;
        public bool PendingPropPrevWroteAny;
    }
}
