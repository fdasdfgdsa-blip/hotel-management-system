CREATE TABLE IF NOT EXISTS rooms (
    id UUID PRIMARY KEY, number TEXT NOT NULL UNIQUE, category TEXT NOT NULL,
    floor INTEGER NOT NULL, price NUMERIC NOT NULL, capacity INTEGER NOT NULL
);
CREATE TABLE IF NOT EXISTS blocked_rooms (
    room_id UUID PRIMARY KEY REFERENCES rooms(id)
);
CREATE TABLE IF NOT EXISTS guests (
    id UUID PRIMARY KEY, name TEXT
);
CREATE TABLE IF NOT EXISTS bookings (
    id UUID PRIMARY KEY, guest_id UUID NOT NULL REFERENCES guests(id),
    room_id UUID NOT NULL REFERENCES rooms(id), arrival DATE NOT NULL,
    departure DATE NOT NULL CHECK (departure > arrival), total NUMERIC NOT NULL, comment TEXT,
    status TEXT NOT NULL CHECK (status IN ('Created','Cancelled','CheckedIn','CheckedOut'))
);
CREATE TABLE IF NOT EXISTS reservations (
    booking_id UUID PRIMARY KEY REFERENCES bookings(id) DEFERRABLE INITIALLY DEFERRED,
    room_id UUID NOT NULL REFERENCES rooms(id), arrival DATE NOT NULL,
    departure DATE NOT NULL CHECK (departure > arrival)
);
CREATE INDEX IF NOT EXISTS ix_reservations_room_period ON reservations(room_id, arrival, departure);
CREATE TABLE IF NOT EXISTS services (
    id UUID PRIMARY KEY, name TEXT NOT NULL UNIQUE, price NUMERIC NOT NULL
);
CREATE TABLE IF NOT EXISTS booking_services (
    id UUID PRIMARY KEY, booking_id UUID NOT NULL REFERENCES bookings(id),
    service_id UUID NOT NULL REFERENCES services(id), quantity INTEGER NOT NULL CHECK (quantity > 0),
    service_date TIMESTAMP NOT NULL, price NUMERIC NOT NULL, UNIQUE(booking_id, service_id)
);

-- Ограничения проверяют новые записи, старые карточки сохраняются.
DO $$
BEGIN
 IF NOT EXISTS (SELECT FROM pg_constraint WHERE conrelid='rooms'::regclass AND conname='room_values') THEN
  ALTER TABLE rooms ADD CONSTRAINT room_values CHECK(price > 0 AND capacity > 0) NOT VALID;
  ALTER TABLE bookings ADD CONSTRAINT booking_values CHECK(total > 0 AND length(comment)<=500) NOT VALID;
  ALTER TABLE guests ADD CONSTRAINT guest_name CHECK(name IS NOT NULL AND length(trim(name)) BETWEEN 1 AND 120) NOT VALID;
  ALTER TABLE services ADD CONSTRAINT service_price CHECK(price > 0) NOT VALID;
  ALTER TABLE booking_services ADD CONSTRAINT ordered_price CHECK(price > 0) NOT VALID;
 END IF;
END $$;

ALTER TABLE bookings ADD COLUMN IF NOT EXISTS arrived_at timestamptz,
 ADD COLUMN IF NOT EXISTS departed_at timestamptz;
CREATE INDEX IF NOT EXISTS occupied_rooms ON bookings(room_id) WHERE status='CheckedIn';

ALTER TABLE bookings ADD COLUMN IF NOT EXISTS created_at timestamptz,
 ADD COLUMN IF NOT EXISTS updated_at timestamptz;
ALTER TABLE bookings ALTER COLUMN created_at SET DEFAULT now(), ALTER COLUMN updated_at SET DEFAULT now();
CREATE TABLE IF NOT EXISTS booking_history(
 booking_id uuid REFERENCES bookings(id), status text NOT NULL, changed_at timestamptz NOT NULL DEFAULT clock_timestamp()
);
CREATE INDEX IF NOT EXISTS history_booking ON booking_history(booking_id,changed_at);

ALTER TABLE booking_services DROP CONSTRAINT IF EXISTS booking_services_booking_id_service_id_key;
CREATE UNIQUE INDEX IF NOT EXISTS one_service_per_day ON booking_services(booking_id,service_id,(service_date::date));

ALTER TABLE rooms ADD COLUMN IF NOT EXISTS archived boolean NOT NULL DEFAULT false;
CREATE TABLE IF NOT EXISTS categories(name text PRIMARY KEY);

CREATE OR REPLACE VIEW billable_services AS
SELECT bs.* FROM booking_services bs
JOIN bookings b ON b.id = bs.booking_id
WHERE b.status <> 'Cancelled'
  AND (b.departed_at IS NULL OR bs.service_date <= (b.departed_at AT TIME ZONE 'Europe/Moscow'));

ALTER TABLE rooms ADD COLUMN IF NOT EXISTS revision integer NOT NULL DEFAULT 1;

ALTER TABLE bookings ADD COLUMN IF NOT EXISTS room_number text;
UPDATE bookings b SET room_number=r.number FROM rooms r
WHERE b.room_id=r.id AND b.room_number IS NULL;

DO $$
BEGIN
 IF NOT EXISTS (SELECT FROM pg_constraint WHERE conrelid='booking_services'::regclass AND conname='quantity_limit') THEN
  ALTER TABLE booking_services ADD CONSTRAINT quantity_limit CHECK (quantity <= 100) NOT VALID;
 END IF;
END $$;

CREATE TABLE IF NOT EXISTS guest_accounts (
    guest_id UUID PRIMARY KEY REFERENCES guests(id),
    email TEXT NOT NULL UNIQUE,
    password_hash TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS guest_sessions (
    token_hash TEXT PRIMARY KEY,
    guest_id UUID NOT NULL REFERENCES guest_accounts(guest_id),
    expires_at TIMESTAMPTZ NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_guest_sessions_expiry ON guest_sessions(expires_at);
