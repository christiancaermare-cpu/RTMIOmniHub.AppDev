import {
  Search, IdCard, UserRound, CalendarPlus, Ticket, History, Megaphone, Timer, Wallet, Printer, Star, LifeBuoy,
  ScanLine, Users, Bus, Route, CalendarClock, UserCog, Activity, ClipboardList, Wrench, Navigation,
  MapPin, Receipt, BookMarked, Link2, PlaneTakeoff, PlaneLanding
} from 'lucide-react';

// ─────────────────────────────────────────────────────────────────────────────
//  EDIT THIS FILE to match your controllers.
//  Each module is a standard table with:
//     GET  endpoint            -> list
//     POST endpoint            -> create
//     PUT  endpoint/{id}       -> update
//     DELETE endpoint/{id}     -> delete
//  Set create/update/remove to false to hide a button.
//  A module without `fields` builds its form from the real columns of your table.
// ─────────────────────────────────────────────────────────────────────────────
const SA = '/api/SuperAdmin';
const DP = '/api/Dispatcher';
const PS = '/api/Passenger';
const TK = '/api/Ticketing';

const ro = { create: false, update: false, remove: false };

export const ROLE_LABEL = {
  passenger: 'Passenger',
  superadmin: 'Super Admin',
  dispatcher: 'Dispatcher Admin',
  ticketing: 'Ticketing Admin'
};

export const MODULES = {
  passenger: [
    // /api/Passenger/routes already exists in your API
    { key: 'search', title: 'Search bus', desc: 'Find buses, routes, destinations and departure times.', icon: Search, endpoint: `${PS}/routes`, ...ro },
    { key: 'profile', title: 'My profile', desc: 'View and update your personal details.', icon: UserRound, kind: 'profile', endpoint: `${PS}/profile` },
    { key: 'book', title: 'Book ticket', desc: 'Pick a bus, choose a schedule and reserve a seat.', icon: CalendarPlus, endpoint: `${PS}/bookings`, update: false, remove: false,
      fields: [{ name: 'tripId', type: 'number' }, { name: 'seatNumber' }] },
    { key: 'tickets', title: 'My ticket', desc: 'Your tickets, booking details and references.', icon: Ticket, endpoint: `${PS}/tickets`, ...ro,
      actions: [
        { label: 'Print', print: true },
        { label: 'Cancel booking', method: 'POST', url: (r, id) => `${PS}/bookings/${r.bookingId ?? id}/cancel`, confirm: 'Cancel this booking?', tone: 'danger' }
      ] },
    { key: 'history', title: 'Booking history', desc: 'Previous and completed reservations.', icon: History, endpoint: `${PS}/bookings/history`, ...ro },
   { key: 'announcements', title: 'Announcements', desc: 'Important notices from Rural Transit Mindanao Inc.', icon: Megaphone, endpoint: '/api/Announcements/active', ...ro },
    { key: 'estimates', title: 'Estimated times', desc: 'Travel duration, departure and arrival times.', icon: Timer, endpoint: `${PS}/routes`, ...ro },
    { key: 'payments', title: 'Manage payment', desc: 'Payment details, transactions and status.', icon: Wallet, endpoint: `${PS}/payments`, ...ro },
    { key: 'print', title: 'Download / Print', desc: 'Print your confirmed bus tickets.', icon: Printer, endpoint: `${PS}/tickets`, ...ro, actions: [{ label: 'Print', print: true }] },
    { key: 'feedback', title: 'Rate & feedback', desc: 'Rate your trip and send feedback.', icon: Star, endpoint: `${PS}/feedback`, update: false, remove: false,
      fields: [{ name: 'tripId', type: 'number' }, { name: 'rating', type: 'number' }, { name: 'comments', type: 'textarea' }] },
    { key: 'support', title: 'Contact support', desc: 'Send questions, concerns or complaints.', icon: LifeBuoy, endpoint: `${PS}/support`, update: false, remove: false,
      fields: [{ name: 'messageType', type: 'select', options: ['Question', 'Concern', 'Complaint'] }, { name: 'subject' }, { name: 'message', type: 'textarea' }] },
    { key: 'verify', title: 'Ticket verification', desc: 'Check whether a ticket is valid and confirmed.', icon: ScanLine, kind: 'verify', endpoint: `${PS}/tickets/verify` }
  ],

 superadmin: [
    {
      key: 'users',
      title: 'User management',
      desc: 'Create, update, and delete accounts for dispatchers, drivers, and other employees.',
      icon: Users,
      endpoint: `${SA}/users`,
      createEndpoint: '/api/Auth/register-employee',
      fields: [
        { name: 'username', label: 'Username' },
        { name: 'mobileNumber', label: 'Mobile Number' },
        { name: 'password', label: 'Password (min 8 chars)', type: 'password' },
        {
          name: 'roleId',
          label: 'Role',
          type: 'select',
          options: [
            { value: 2, label: 'Dispatcher Admin' },
            { value: 3, label: 'Ticketing Admin' },
            { value: 4, label: 'Driver / Conductor / Employee' },
          ],
        },
        { name: 'employeeCode', label: 'Employee Code' },
        { name: 'fullName', label: 'Full Name' },
        {
          name: 'employeeType',
          label: 'Employee Type',
          type: 'select',
          options: ['Dispatcher', 'Ticketing', 'Driver', 'Conductor', 'Admin'],
        },
        { name: 'adminLevel', label: 'Admin Level' },
        { name: 'assignedTerminal', label: 'Assigned Terminal' },
      ],
    },
    {
      key: 'buses',
      title: 'Bus management',
      desc: 'Add new buses, update bus information, and remove inactive buses.',
      icon: Bus,
      endpoint: `${SA}/buses`,
      fields: [
        { name: 'plateNumber', label: 'Plate Number' },
        { name: 'busNumber', label: 'Bus Number' },
        { name: 'busType', label: 'Bus Type' },
        { name: 'busStatus', label: 'Bus Status' },
      ],
    },
    {
      key: 'routes',
      title: 'Route management',
      desc: 'Add, edit, and delete bus routes and destinations.',
      icon: Route,
      endpoint: `${SA}/routes`,
      fields: [
        { name: 'routeCode', label: 'Route Code' },
        { name: 'origin', label: 'Origin' },
        { name: 'destination', label: 'Destination' },
        { name: 'distanceKm', label: 'Distance (km)', type: 'number' },
        { name: 'estimatedDurationMinutes', label: 'Estimated Duration (Hours & Minutes)', type: 'duration' },
        { name: 'baseFare', label: 'Base Fare', type: 'number' },
      ],
    },
    {
      key: 'schedules',
      title: 'Schedule management',
      desc: 'Create and manage bus schedules.',
      icon: CalendarClock,
      endpoint: `${SA}/schedules`,
    },
    {
      key: 'employees',
      title: 'Employee management',
      desc: 'Manage driver and conductor status (On Duty or On Leave).',
      icon: IdCard,
      endpoint: `${SA}/employees`,
    },
         { 
          
          key: 'announcements', title: 'Announcements', desc: 'Post important notices for passengers.', icon: Megaphone, endpoint: `${SA}/announcements`, update: false,
      fields: [{ name: 'title' }, { name: 'message', type: 'textarea' },
               { name: 'category', type: 'select', options: ['general', 'delay', 'schedule', 'job'] }] },
    {
      key: 'monitor',
      title: 'Monitor operation',
      desc: 'View bus departures, arrivals, and terminal activities.',
      icon: Activity,
      endpoint: `${SA}/trips`,
      create: false,
      update: false,
      remove: false,
    },
  ],
  dispatcher: [
    { key: 'bus-assign', title: 'Bus assignment', desc: 'Assign available buses to routes and trips.', icon: Link2, endpoint: `${DP}/bus-assignments`,
      fields: [{ name: 'tripId', type: 'number' }, { name: 'busId', type: 'number' }] },
    { key: 'driver-assign', title: 'Driver assignment', desc: 'Assign drivers to their designated buses and trips.', icon: UserCog, endpoint: `${DP}/driver-assignments`,
      fields: [{ name: 'busAssignmentId', type: 'number' }, { name: 'employeeId', type: 'number' }] },
    { key: 'trips', title: 'Trip scheduling', desc: 'Organize daily trips and departure intervals.', icon: CalendarClock, endpoint: `${DP}/trips`,
      fields: [{ name: 'scheduleId', type: 'number' }, { name: 'tripDate', type: 'date' }, { name: 'scheduledDeparture', type: 'datetime' }] },
    { key: 'departures', title: 'Bus departure', desc: 'Record the actual departure time of buses.', icon: PlaneTakeoff, endpoint: `${DP}/trips`, ...ro,
      actions: [{ label: 'Record departure', method: 'POST', url: (r, id) => `${DP}/trips/${id}/depart` }] },
    { key: 'arrivals', title: 'Bus arrivals', desc: 'Record when buses arrive at the terminal.', icon: PlaneLanding, endpoint: `${DP}/trips`, ...ro,
      actions: [{ label: 'Record arrival', method: 'POST', url: (r, id) => `${DP}/trips/${id}/arrive` }] },
    { key: 'status', title: 'Bus status', desc: 'Available, on trip or under maintenance.', icon: Wrench, endpoint: `${DP}/buses`, create: false, remove: false },
    { key: 'records', title: 'Trip records', desc: 'Complete and ongoing trips.', icon: ClipboardList, endpoint: `${DP}/trips/records`, ...ro }
  ],

  ticketing: [
    { key: 'tickets', title: 'Ticket management', desc: 'Sell, edit, cancel and reprint tickets.', icon: Ticket, endpoint: `${TK}/tickets`,
      fields: [{ name: 'bookingId', type: 'number' }], actions: [{ label: 'Reprint', print: true }] },
    { key: 'bookings', title: 'Booking management', desc: 'Manage passenger reservations and bookings.', icon: BookMarked, endpoint: `${TK}/bookings`,
      fields: [{ name: 'passengerId', type: 'number' }, { name: 'tripId', type: 'number' }, { name: 'seatNumber' }] },
    { key: 'payments', title: 'Manage payment', desc: 'Record payments and receipts.', icon: Receipt, endpoint: `${TK}/payments`,
      fields: [{ name: 'bookingId', type: 'number' }, { name: 'amount', type: 'number' }, { name: 'paymentMethod', type: 'select', options: ['Cash', 'GCash', 'Card', 'BankTransfer'] }] },
    { key: 'passengers', title: 'Passenger management', desc: 'Passenger names and contact details.', icon: MapPin, endpoint: `${TK}/passengers`, create: false, remove: false },
    { key: 'verify', title: 'Ticket verification', desc: 'Verify a ticket reference at the gate.', icon: ScanLine, kind: 'verify', endpoint: `${TK}/tickets/verify` }
  ]
};