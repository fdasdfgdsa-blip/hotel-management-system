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
