using System;

namespace Schedule2.Core.Logistics
{
    // FishNet can reuse client numbers. Keep a strong reference to the actual
    // connection for the lifetime of a pending acknowledgement.
    public sealed class JoinReceipt
    {
        private readonly object _connection;
        private readonly IntPtr _pointer;
        public string Layout { get; }
        public string Token { get; }

        private JoinReceipt(object connection, IntPtr pointer, string layout)
        {
            _connection = connection;
            _pointer = pointer;
            Layout = layout;
            Token = Guid.NewGuid().ToString("N") + "/" + layout;
        }

        public bool SameConnection(object connection, IntPtr pointer) =>
            ReferenceEquals(connection, _connection) || pointer != IntPtr.Zero && pointer == _pointer;

        public static JoinReceipt Request(JoinReceipt? pending, object connection, IntPtr pointer, string layout) =>
            pending != null && pending.Layout == layout && pending.SameConnection(connection, pointer)
                ? pending : new JoinReceipt(connection, pointer, layout);

        public bool Accepts(object connection, IntPtr pointer, string reply) =>
            SameConnection(connection, pointer) && reply.Length == Token.Length + 1 &&
            (reply[0] == 'A' || reply[0] == 'P') && reply.EndsWith(Token, StringComparison.Ordinal);
    }
}
