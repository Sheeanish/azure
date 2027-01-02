namespace Azure.Infrastructure;

/// <summary>
/// Schema of workspace.db. Released steps never change: add a new one instead. No column may hold a
/// password, cookie, token or header.
/// </summary>
public static class WorkspaceSchema
{
    public static IReadOnlyList<Migration> Migrations { get; } =
    [
        new(1, """
            CREATE TABLE workspace (
                id TEXT PRIMARY KEY,
                layout_mode TEXT NOT NULL,
                active_instance_id TEXT REFERENCES instance(id) DEFERRABLE INITIALLY DEFERRED,
                active_collection_id TEXT REFERENCES collection(id) DEFERRABLE INITIALLY DEFERRED
            ) STRICT;
            CREATE TABLE browser_profile (
                id TEXT PRIMARY KEY,
                engine_profile_name TEXT NOT NULL UNIQUE,
                created_at TEXT NOT NULL
            ) STRICT;
            CREATE TABLE saved_identity (
                id TEXT PRIMARY KEY,
                display_name TEXT NOT NULL,
                profile_id TEXT NOT NULL UNIQUE REFERENCES browser_profile(id),
                created_at TEXT NOT NULL,
                last_used_at TEXT,
                position INTEGER NOT NULL
            ) STRICT;
            CREATE TABLE site_account_binding (
                id TEXT PRIMARY KEY,
                identity_id TEXT NOT NULL REFERENCES saved_identity(id),
                site_origin TEXT NOT NULL,
                account_label TEXT NOT NULL,
                UNIQUE (identity_id, site_origin)
            ) STRICT;
            CREATE TABLE instance (
                id TEXT PRIMARY KEY,
                profile_id TEXT NOT NULL REFERENCES browser_profile(id),
                restore_uri TEXT NOT NULL,
                restore_state TEXT NOT NULL CHECK (restore_state IN ('open', 'paused', 'closed')),
                is_muted INTEGER NOT NULL,
                position INTEGER NOT NULL
            ) STRICT;
            CREATE TABLE collection (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                position INTEGER NOT NULL
            ) STRICT;
            CREATE TABLE collection_member (
                collection_id TEXT NOT NULL REFERENCES collection(id),
                instance_id TEXT NOT NULL REFERENCES instance(id),
                position INTEGER NOT NULL,
                PRIMARY KEY (collection_id, instance_id)
            ) STRICT
            """),
    ];
}
