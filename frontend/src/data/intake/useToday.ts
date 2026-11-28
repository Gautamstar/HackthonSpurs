import { useEffect, useState } from "react";
import { today } from "./accept";

/** Today as YYYY-MM-DD, rechecked each minute and when the tab is shown again. */
export function useToday() {
  const [date, setDate] = useState(() => today());
  useEffect(() => {
    const check = () => setDate(today());
    const timer = setInterval(check, 60_000);
    document.addEventListener("visibilitychange", check);
    return () => {
      clearInterval(timer);
      document.removeEventListener("visibilitychange", check);
    };
  }, []);
  return date;
}
