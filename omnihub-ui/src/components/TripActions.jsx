export default function TripActions({ trip, role, token, onDone }) {
  if (role !== "Dispatcher" || trip.actualArrival) return null;
  const action = trip.actualDeparture ? "arrive" : "depart";

  const record = async () => {
    const res = await fetch(`/api/trips/${trip.tripId}/${action}`, {
      method: "PATCH",
      headers: { Authorization: `Bearer ${token}` },
    });
    if (res.ok) onDone();
    else alert(`Failed (${res.status})`);
  };

  return <button onClick={record}>{action === "depart" ? "Depart" : "Arrive"}</button>;
}