namespace GsPlugin.Services {
    public enum SyncLibraryResult {
        Success,
        Cooldown,
        Skipped,

        /// <summary>
        /// Changes are owed but nothing was sent, because the library they belong to is not settled
        /// or the data could not be read. Worth another try soon.
        /// </summary>
        Deferred,
        Error
    }
}
