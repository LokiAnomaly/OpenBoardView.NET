using System.Reflection;
using System.Runtime.InteropServices;

namespace OpenBoardView.Core;

/// <param name="Side">0 is the top of the board, 1 the bottom.</param>
public sealed record Annotation(int Id, int Side, int X, int Y, string Net, string Part, string Pin, string Note);

/// <summary>
/// Notes on a board, kept next to it in the same SQLite database as the original uses
/// (board_ext.sqlite3). Uses the SQLite that comes with Windows or the Linux distribution.
/// </summary>
public sealed class AnnotationStore(string boardPath)
{
    public string DatabasePath { get; } = DatabaseFor(boardPath);

    private static string DatabaseFor(string path)
    {
        var dot = path.LastIndexOf('.');
        return (dot < 0 ? path : path[..dot] + "_" + path[(dot + 1)..]) + ".sqlite3";
    }

    /// <summary>Reading does not create the database.</summary>
    public IReadOnlyList<Annotation> Load()
    {
        var found = new List<Annotation>();
        if (!File.Exists(DatabasePath)) return found;
        Run("SELECT id,side,posx,posy,net,part,pin,note FROM annotations WHERE visible=1;", [], row =>
        {
            string Text(int column) => Marshal.PtrToStringUTF8(Sqlite.ColumnText(row, column)) ?? "";
            found.Add(new(Sqlite.ColumnInt(row, 0), Sqlite.ColumnInt(row, 1), Sqlite.ColumnInt(row, 2),
                Sqlite.ColumnInt(row, 3), Text(4), Text(5), Text(6), Text(7)));
        });
        return found;
    }

    public void Add(int side, int x, int y, string net, string part, string pin, string note)
    {
        Run("CREATE TABLE IF NOT EXISTS annotations(id INTEGER PRIMARY KEY AUTOINCREMENT,visible INTEGER," +
            "pin TEXT,part TEXT,net TEXT,posx INTEGER,posy INTEGER,side INTEGER,note TEXT);", []);
        Run("INSERT INTO annotations (visible,side,posx,posy,net,part,pin,note) VALUES (1,?,?,?,?,?,?,?);",
            [side, x, y, net, part, pin, note]);
    }

    public void Update(int id, string note) => Run("UPDATE annotations SET note=? WHERE id=?;", [note, id]);

    /// <summary>Hides the note; the original never deletes rows either.</summary>
    public void Remove(int id) => Run("UPDATE annotations SET visible=0 WHERE id=?;", [id]);

    private void Run(string sql, object[] values, Action<IntPtr>? row = null)
    {
        const int readWrite = 2, create = 4, ok = 0, hasRow = 100, done = 101;
        var result = Sqlite.Open(DatabasePath, out var database, readWrite | create, IntPtr.Zero);
        var statement = IntPtr.Zero;
        try
        {
            void Check(int code)
            {
                if (code != ok) throw new IOException($"Annotations: {Marshal.PtrToStringUTF8(Sqlite.Error(database))}");
            }
            Check(result);
            Check(Sqlite.Prepare(database, sql, -1, out statement, IntPtr.Zero));
            for (var i = 0; i < values.Length; i++)
                Check(values[i] is int number
                    ? Sqlite.BindInt(statement, i + 1, number)
                    : Sqlite.BindText(statement, i + 1, (string)values[i], -1, new IntPtr(-1))); // -1: copy the text
            int step;
            while ((step = Sqlite.Step(statement)) == hasRow) row?.Invoke(statement);
            if (step != done) Check(step);
        }
        finally
        {
            Sqlite.Finalize(statement);
            Sqlite.Close(database);
        }
    }

    private static class Sqlite
    {
        private const string Library = "sqlite3";

        static Sqlite() => NativeLibrary.SetDllImportResolver(typeof(Sqlite).Assembly, Resolve);

        private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? search) =>
            name != Library ? IntPtr.Zero : NativeLibrary.Load(
                OperatingSystem.IsWindows() ? "winsqlite3.dll"
                : OperatingSystem.IsMacOS() ? "libsqlite3.dylib" : "libsqlite3.so.0");

        [DllImport(Library, EntryPoint = "sqlite3_open_v2")]
        public static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr database, int flags, IntPtr vfs);
        [DllImport(Library, EntryPoint = "sqlite3_close")] public static extern int Close(IntPtr database);
        [DllImport(Library, EntryPoint = "sqlite3_errmsg")] public static extern IntPtr Error(IntPtr database);
        [DllImport(Library, EntryPoint = "sqlite3_prepare_v2")]
        public static extern int Prepare(IntPtr database, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport(Library, EntryPoint = "sqlite3_bind_int")] public static extern int BindInt(IntPtr statement, int index, int value);
        [DllImport(Library, EntryPoint = "sqlite3_bind_text")]
        public static extern int BindText(IntPtr statement, int index, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int length, IntPtr destructor);
        [DllImport(Library, EntryPoint = "sqlite3_step")] public static extern int Step(IntPtr statement);
        [DllImport(Library, EntryPoint = "sqlite3_column_int")] public static extern int ColumnInt(IntPtr statement, int column);
        [DllImport(Library, EntryPoint = "sqlite3_column_text")] public static extern IntPtr ColumnText(IntPtr statement, int column);
        [DllImport(Library, EntryPoint = "sqlite3_finalize")] public static extern int Finalize(IntPtr statement);
    }
}
