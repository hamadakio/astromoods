// Connects via local SignalR client with automatic fallback to native Server-Sent Events (/api/events)
export function connectLiveUpdates(handlers) {
  let activeCleanup = null;

  const trySse = () => {
    const source = new EventSource("/api/events");
    const bind = (eventName, fn) => {
      source.addEventListener(eventName, (ev) => {
        try {
          const data = JSON.parse(ev.data);
          fn?.(data);
        } catch {
          // ignore malformed payload
        }
      });
    };
    bind("SessionInit", handlers.onSessionInit);
    bind("StateUpdated", handlers.onStateUpdated);
    bind("ModeChanged", handlers.onModeChanged);
    bind("HeartbeatUpdated", handlers.onHeartbeatUpdated);
    bind("CommandExecuted", handlers.onCommandExecuted);
    activeCleanup = () => source.close();
  };

  if (window.signalR && window.signalR.HubConnectionBuilder) {
    const conn = new window.signalR.HubConnectionBuilder()
      .withUrl("/hubs/inventory")
      .withAutomaticReconnect([0, 1000, 2000, 5000])
      .build();

    conn.on("StateUpdated", (d) => handlers.onStateUpdated?.(d));
    conn.on("ModeChanged", (d) => handlers.onModeChanged?.(d));
    conn.on("HeartbeatUpdated", (d) => handlers.onHeartbeatUpdated?.(d));
    conn.on("CommandExecuted", (d) => handlers.onCommandExecuted?.(d));

    conn.start()
      .then(() => {
        activeCleanup = () => conn.stop();
      })
      .catch(() => {
        trySse();
      });
  } else {
    trySse();
  }

  return () => activeCleanup?.();
}
