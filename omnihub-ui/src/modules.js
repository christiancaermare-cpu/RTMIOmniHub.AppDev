import {
  Search, IdCard, UserRound, CalendarPlus, Ticket, History, Megaphone, Timer, Wallet, Printer, Star, LifeBuoy,
  ScanLine, Users, Bus, Route, CalendarClock, UserCog, Activity, ClipboardList, Wrench, Navigation,
   MapPin, Receipt, BookMarked, Link2, BusFront
} from 'lucide-react';

const SA = '/api/SuperAdmin';
const DP = '/api/Dispatcher';
const DPO = '/api/DispatcherOps';
const PS = '/api/Passenger';
const PI = '/api/PassengerInfo';
const TKO = '/api/TicketingOps';

const ro = { create: false, update: false, remove: false };

// Bus terminals across Mindanao (edit this list to match the terminals RTMI really serves)
const TERMINALS = [
  'Bayugan Terminal', 'Bislig Terminal', 'Butuan Terminal', 'Cabadbaran Terminal',
  'Cagayan de Oro Terminal', 'Cotabato City Terminal', 'Dapitan Terminal', 'Davao City Terminal',
  'Digos Terminal', 'Dipolog Terminal', 'El Salvador Terminal', 'General Santos Terminal',
  'Gingoog Terminal', 'Iligan Terminal', 'Ipil Terminal', 'Isabela City Terminal',
  'Kidapawan Terminal', 'Koronadal Terminal', 'Malaybalay Terminal', 'Marawi Terminal',
  'Mati Terminal', 'Oroquieta Terminal', 'Ozamiz Terminal', 'Pagadian Terminal',
  'Panabo Terminal', 'Sindangan Terminal', 'Surigao Terminal', 'Tacurong Terminal',
  'Tagum Terminal', 'Tandag Terminal', 'Tangub Terminal', 'Valencia Terminal',
  'Zamboanga City Terminal',
];

// Label for the "choose a trip" dropdowns
const tripLabel = (r) =>
  `${r.routeCode} · ${r.origin} → ${r.destination} · ` +
  `${new Date(r.scheduledDeparture).toLocaleString('en-PH', { dateStyle: 'medium', timeStyle: 'short' })} · ₱${r.fare}`;

const tripField = (endpoint) => ({
  name: 'tripId', label: 'Trip', type: 'select', numeric: true,
  optionsFrom: { endpoint, value: 'tripId', label: tripLabel },
});

export const ROLE_LABEL = {
  passenger: 'Passenger',
  superadmin: 'Super Admin',
  dispatcher: 'Dispatcher Admin',
  ticketing: 'Ticketing Admin'
};

export const MODULES = {
  passenger: [
    { key: 'search', title: 'Search bus', desc: 'Find buses, routes, destinations and departure times.', icon: Search, endpoint: `${PI}/routes`, ...ro },
    { key: 'profile', title: 'My profile', desc: 'View and update your personal details.', icon: UserRound, kind: 'profile', endpoint: `${PS}/profile` },
    { key: 'book', title: 'Book ticket', desc: 'Pick an upcoming trip, enter your seat and reserve it.', icon: CalendarPlus, endpoint: `${PS}/bookings`, update: false, remove: false,
      fields: [
        {
          name: 'tripId',
          label: 'Trip',
          type: 'select',
          numeric: true,
          required: true,
          optionsFrom: {
            endpoint: `${PS}/trip-options`,
            value: 'tripId',
            empty: 'No upcoming trips available',
            label: (r) =>
              `${r.routeCode} · ${r.origin} → ${r.destination} · ` +
              `${new Date(r.scheduledDeparture).toLocaleString('en-PH', { dateStyle: 'medium', timeStyle: 'short' })} · ₱${r.fare}`,
          },
        },
        { name: 'seatNumber', label: 'Seat (e.g. S01, or S01, S02 for two)', required: true },
      ],
    },
    { key: 'tickets', title: 'My ticket', desc: 'Your tickets, booking details and references.', icon: Ticket, endpoint: `${PS}/tickets`, ...ro,
      actions: [
        { label: 'Print', print: true },
        { label: 'Cancel booking', method: 'POST', url: (r, id) => `${PS}/bookings/${r.bookingId ?? id}/cancel`, confirm: 'Cancel this booking?', tone: 'danger' }
      ] },
    { key: 'history', title: 'Booking history', desc: 'Previous and completed reservations.', icon: History, endpoint: `${PS}/bookings/history`, ...ro },
    { key: 'announcements', title: 'Announcements', desc: 'Important notices from Rural Transit Mindanao Inc.', icon: Megaphone, endpoint: '/api/Announcements/active', ...ro },
    { key: 'estimates', title: 'Estimated times', desc: 'Travel duration, departure and arrival times.', icon: Timer, endpoint: `${PI}/routes`, ...ro },
    { key: 'payments', title: 'Manage payment', desc: 'Payment details, transactions and status.', icon: Wallet, endpoint: `${PS}/payments`, ...ro },
    { key: 'print', title: 'Download / Print', desc: 'Print your confirmed bus tickets.', icon: Printer, endpoint: `${PS}/tickets`, ...ro, actions: [{ label: 'Print', print: true }] },
    { key: 'support', title: 'Contact support', desc: 'Send questions, concerns or complaints.', icon: LifeBuoy, endpoint: `${PS}/support`, update: false, remove: false,
      fields: [
        { name: 'subject', label: 'Subject', required: true },
        { name: 'body', label: 'Message', type: 'textarea', required: true },
      ] },
    { key: 'verify', title: 'Ticket verification', desc: 'Check whether a ticket is valid and confirmed.', icon: ScanLine, kind: 'verify', endpoint: `${PS}/tickets/verify` }
  ],

  superadmin: [
    {
      key: 'users',
      title: 'User management',
      desc: 'Create, update, and delete Passenger, Dispatcher Admin and Ticketing Admin accounts.',
      icon: Users,
      endpoint: `${SA}/users`,
      createEndpoint: '/api/Auth/register-employee',
      fields: [
        { name: 'username', label: 'Username' },
        { name: 'mobileNumber', label: 'Mobile Number' },
        { name: 'password', label: 'Password (min 8 chars)', type: 'password' },
        { name: 'employeeCode', label: 'Employee Code' },
        { name: 'fullName', label: 'Full Name' },
        {
          name: 'employeeType',
          label: 'Employee Type',
          type: 'select',
          options: [
            { value: 'Dispatcher', label: 'Dispatcher Admin' },
            { value: 'Ticketing', label: 'Ticketing Admin' },
          ],
        },
        { name: 'assignedTerminal', label: 'Assigned Terminal', type: 'select', options: TERMINALS },
      ],
      // Edit gets its own short form instead of showing unrelated columns
      noExtras: true,
      editFields: [
        { name: 'username', label: 'Username' },
        { name: 'mobileNumber', label: 'Mobile Number' },
        { name: 'roleId', label: 'Role', type: 'select', numeric: true,
          options: [
            { value: 1, label: 'Passenger' },
            { value: 2, label: 'Dispatcher Admin' },      // CHECK these IDs against your Roles table
            { value: 3, label: 'Ticketing Admin' },
            { value: 4, label: 'Driver / Conductor / Inspector' },
          ] },
        { name: 'password', label: 'New Password (leave blank to keep)', type: 'password' },
        { name: 'isActive', label: 'Active (untick to switch the account off)', type: 'checkbox' },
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
        { name: 'busName', label: 'Bus Name (e.g. Bus 004)' },
        { name: 'busType', label: 'Bus Type', type: 'select', options: ['Regular', 'Airconditioned'] },
        { name: 'seatingCapacity', label: 'Seating Capacity', type: 'number' },
        { name: 'busStatus', label: 'Bus Status', type: 'select', options: ['Available', 'On Travel', 'Maintenance'] },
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
      hide: ['adminLevel'],
      fields: [
        { name: 'employeeCode', label: 'Employee Code' },
        { name: 'userId', label: 'User ID', type: 'number' },
        { name: 'fullName', label: 'Full Name' },
        {
          name: 'employeeType',
          label: 'Employee Type',
          type: 'select',
          options: ['Super Admin', 'Dispatcher Admin', 'Ticketing Admin', 'Driver', 'Conductor', 'Inspector'],
        },
        { name: 'assignedTerminal', label: 'Assigned Terminal', type: 'select', options: TERMINALS },
        {
          name: 'employmentStatus',
          label: 'Employment Status',
          type: 'select',
          default: 'Active',
          options: ['Active', 'On Duty', 'On Leave', 'Inactive'],
        },
      ],
    },
    {
      key: 'announcements',
      title: 'Announcements',
      desc: 'Post important notices for passengers.',
      icon: Megaphone,
      endpoint: `${SA}/announcements`,
      update: false,
      fields: [
        { name: 'title' },
        { name: 'message', type: 'textarea' },
        { name: 'category', type: 'select', options: [
          { value: 'job_hiring', label: 'Job hiring' },
          { value: 'cancellation', label: 'Cancellation' },
          { value: 'delay', label: 'Delay' },
          { value: 'schedule_change', label: 'Schedule change' },
          { value: 'departure_reminder', label: 'Departure reminder' },
          { value: 'general', label: 'General' },
        ] },
      ],
    },
    {
      key: 'monitor',
      title: 'Monitor operation',
      desc: 'View bus departures, arrivals, and terminal activities.',
      icon: Activity,
      endpoint: `${SA}/trips`,
      hide: ['actualDeparture', 'actualArrival'],
      create: false,
      update: false,
      remove: false,
    },
  ],

    dispatcher: [
    { key: 'bus-assign', title: 'Bus assignment', desc: 'Assign available buses to routes and trips.', icon: Link2, endpoint: `${DPO}/bus-assignments`, update: false,
      fields: [
        { name: 'tripId', label: 'Trip', type: 'select', numeric: true, required: true,
          optionsFrom: { endpoint: `${DPO}/trip-options`, value: 'tripId', empty: 'No upcoming trips: schedule one first', label: tripLabel } },
        { name: 'busId', label: 'Bus', type: 'select', numeric: true, required: true,
          optionsFrom: { endpoint: `${DPO}/bus-options`, value: 'optionId', empty: 'No buses available', label: (r) => r.label } },
      ] },
          { key: 'monitor', title: 'Monitor operation', desc: 'Record bus departures and arrivals.', icon: Activity, endpoint: `${DPO}/trips`, ...ro,
      actions: [
        { label: 'Record departure', method: 'POST', url: (r, id) => `${DPO}/trips/${id}/depart` },
        { label: 'Record arrival', method: 'POST', url: (r, id) => `${DPO}/trips/${id}/arrive` },
      ] },
    // No `fields`: the form is built from the real columns of the table
    { key: 'driver-assign', title: 'Driver assignment', desc: 'Assign drivers to their designated buses and trips.', icon: UserCog, endpoint: `${DPO}/driver-assignments` },
    { key: 'trips', title: 'Trip scheduling', desc: 'Organize daily trips and departure intervals.', icon: CalendarClock, endpoint: `${DPO}/trips`, update: false,
      fields: [
        { name: 'routeId', label: 'Route', type: 'select', numeric: true, required: true,
          optionsFrom: { endpoint: `${DPO}/route-options`, value: 'routeId', empty: 'No routes available',
            label: (r) => `${r.routeCode} · ${r.origin} → ${r.destination} · ₱${r.baseFare}` } },
        { name: 'scheduleId', label: 'Schedule', type: 'select', numeric: true, required: true,
          optionsFrom: { endpoint: `${DPO}/schedule-options`, value: 'optionId', empty: 'No schedules: create one in Super Admin first', label: (r) => r.label } },
        { name: 'scheduledDeparture', label: 'Departure Date & Time', type: 'datetime', required: true },
        { name: 'fare', label: 'Fare (leave blank to use the route fare)', type: 'number' },
      ] },
    { key: 'departures', title: 'Bus departure', desc: 'Record the actual departure time of buses.', icon: Bus, endpoint: `${DPO}/trips`, ...ro,
      actions: [{ label: 'Record departure', method: 'POST', url: (r, id) => `${DPO}/trips/${id}/depart` }] },
    { key: 'arrivals', title: 'Bus arrivals', desc: 'Record when buses arrive at the terminal.', icon: BusFront, endpoint: `${DPO}/trips`, ...ro,
      actions: [{ label: 'Record arrival', method: 'POST', url: (r, id) => `${DPO}/trips/${id}/arrive` }] },
    { key: 'status', title: 'Bus status', desc: 'Available, on trip or under maintenance.', icon: Wrench, endpoint: `${DPO}/buses`, create: false, remove: false },
    { key: 'records', title: 'Trip records', desc: 'Complete and ongoing trips.', icon: ClipboardList, endpoint: `${DPO}/trips/records`, ...ro }
  ],

  ticketing: [
    { key: 'tickets', title: 'Ticket management', desc: 'View, cancel and reprint tickets.', icon: Ticket, endpoint: `${TKO}/tickets`, ...ro,
      actions: [
        { label: 'Reprint', print: true },
        { label: 'Cancel booking', method: 'POST', url: (r, id) => `${TKO}/bookings/${r.bookingId ?? id}/cancel`, confirm: 'Cancel this booking?', tone: 'danger' }
      ] },
    { key: 'bookings', title: 'Booking management', desc: 'Sell tickets and manage passenger reservations.', icon: BookMarked, endpoint: `${TKO}/bookings`, update: false, remove: false,
      fields: [
        tripField(`${TKO}/trip-options`),
        { name: 'passengerName', label: 'Passenger Name' },
        { name: 'passengerPhone', label: 'Passenger Phone' },
        { name: 'passengerEmail', label: 'Passenger Email' },
        { name: 'seatNumber', label: 'Seat Number (e.g. S01, S02)' },
      ],
      actions: [
        { label: 'Cancel', method: 'POST', url: (r, id) => `${TKO}/bookings/${r.bookingId ?? id}/cancel`, confirm: 'Cancel this booking?', tone: 'danger' }
      ] },
    { key: 'payments', title: 'Manage payment', desc: 'Record payments and receipts.', icon: Receipt, endpoint: `${TKO}/payments`, update: false, remove: false,
      fields: [
        { name: 'bookingId', label: 'Booking', type: 'select', numeric: true,
          optionsFrom: { endpoint: `${TKO}/bookings`, value: 'bookingId',
            label: (r) => `${r.bookingReference} · ${r.passengerName} · ₱${r.totalAmount}` } },
        { name: 'amount', label: 'Amount', type: 'number' },
        { name: 'paymentMethod', label: 'Payment Method', type: 'select', options: ['Cash', 'GCash', 'Card', 'BankTransfer'],
          optionsFrom: { endpoint: `${TKO}/payments/methods`, value: 'value', label: (r) => r.label } },
        { name: 'providerTransactionRef', label: 'Reference No. (optional)' },
      ] },
    { key: 'passengers', title: 'Passenger management', desc: 'Passenger names and contact details.', icon: MapPin, endpoint: `${TKO}/passengers`, ...ro },
    { key: 'verify', title: 'Ticket verification', desc: 'Check whether a ticket is valid and confirmed.', icon: ScanLine, kind: 'verify', endpoint: `${TKO}/tickets/verify` }
  ]
};