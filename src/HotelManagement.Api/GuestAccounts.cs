namespace HotelManagement.Api;

internal sealed partial class HotelStore
{
    public bool AddAccount(Guid id, string email, string hash) =>
        Execute("""
            INSERT INTO guest_accounts (guest_id, email, password_hash)
            VALUES (@id, @email, @hash) ON CONFLICT DO NOTHING
            """, ("@id", id), ("@email", email), ("@hash", hash)) == 1;

    public bool HasAccount(Guid id) =>
        Query("SELECT 1 FROM guest_accounts WHERE guest_id=@id", _ => true, ("@id", id)).Any();

    public (Guid Id, string PasswordHash)? Account(string email) =>
        Query<(Guid, string)?>("SELECT guest_id, password_hash FROM guest_accounts WHERE email=@email",
            row => (row.GetGuid(0), row.GetString(1)), ("@email", email)).SingleOrDefault();

    public void StartSession(Guid guestId, string hash)
    {
        Execute("DELETE FROM guest_sessions WHERE expires_at <= now()");
        Execute("""
            INSERT INTO guest_sessions (token_hash, guest_id, expires_at)
            VALUES (@hash, @id, now() + interval '12 hours')
            """, ("@hash", hash), ("@id", guestId));
    }

    public Guid? SessionGuest(string hash) =>
        Query<Guid?>("SELECT guest_id FROM guest_sessions WHERE token_hash=@hash AND expires_at > now()",
            row => row.GetGuid(0), ("@hash", hash)).SingleOrDefault();

    public void EndAllSessions(Guid id) =>
        Execute("DELETE FROM guest_sessions WHERE guest_id=@id", ("@id", id));

    public void EndSession(string hash) =>
        Execute("DELETE FROM guest_sessions WHERE token_hash=@hash", ("@hash", hash));
}
