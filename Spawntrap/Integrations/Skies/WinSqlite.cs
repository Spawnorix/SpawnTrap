using System.Runtime.InteropServices;

namespace Spawntrap.Integrations.Skies
{
    internal sealed class WinSqlite : IDisposable
    {
        private const string Lib = "winsqlite3.dll";
        private const int SQLITE_OK = 0, SQLITE_ROW = 100, SQLITE_DONE = 101;
        private const int SQLITE_OPEN_READWRITE = 0x2;

        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int bytes, out IntPtr stmt, IntPtr tail);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_bind_blob(IntPtr stmt, int index, byte[] data, int bytes, IntPtr destructor);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_column_bytes(IntPtr stmt, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern long sqlite3_column_int64(IntPtr stmt, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern int sqlite3_column_type(IntPtr stmt, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.StdCall)] private static extern IntPtr sqlite3_errmsg(IntPtr db);

        private static readonly IntPtr SQLITE_TRANSIENT = new(-1);

        private IntPtr _db;

        public WinSqlite(string path)
        {
            int rc = sqlite3_open_v2(Encoding.UTF8.GetBytes(path + "\0"), out _db, SQLITE_OPEN_READWRITE, IntPtr.Zero);
            if (rc != SQLITE_OK)
                throw new Exception($"Could not open {path}: {Error()}");
            sqlite3_busy_timeout(_db, 5000);
        }

        private string Error() => Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)) ?? "unknown error";

        private IntPtr Prepare(string sql)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(sql + "\0");
            if (sqlite3_prepare_v2(_db, bytes, bytes.Length, out IntPtr stmt, IntPtr.Zero) != SQLITE_OK)
                throw new Exception($"SQL error: {Error()}");
            return stmt;
        }

        public List<(byte[] id, long size)> FileEntries()
        {
            var list = new List<(byte[], long)>();
            IntPtr stmt = Prepare("select id, size from files where content is null");
            try
            {
                while (sqlite3_step(stmt) == SQLITE_ROW)
                {
                    int n = sqlite3_column_bytes(stmt, 0);
                    var id = new byte[n];
                    if (n > 0)
                        Marshal.Copy(sqlite3_column_blob(stmt, 0), id, 0, n);
                    list.Add((id, sqlite3_column_int64(stmt, 1)));
                }
            }
            finally
            {
                sqlite3_finalize(stmt);
            }
            return list;
        }

        private void Run(string sql, byte[] id, long? value)
        {
            IntPtr stmt = Prepare(sql);
            try
            {
                int index = 1;
                if (value is not null)
                    sqlite3_bind_int64(stmt, index++, value.Value);
                sqlite3_bind_blob(stmt, index, id, id.Length, SQLITE_TRANSIENT);
                if (sqlite3_step(stmt) != SQLITE_DONE)
                    throw new Exception($"SQL error: {Error()}");
            }
            finally
            {
                sqlite3_finalize(stmt);
            }
        }

        public void SetSize(byte[] id, long size) => Run("update files set size = ? where id = ?", id, size);

        public void Delete(byte[] id) => Run("delete from files where id = ?", id, null);

        public void Dispose()
        {
            if (_db != IntPtr.Zero)
            {
                sqlite3_close_v2(_db);
                _db = IntPtr.Zero;
            }
        }
    }
}
