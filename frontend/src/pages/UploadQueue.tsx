import { ProgressBar } from "../components/ProgressBar";

/** Present the queue’s trusted processing labels without inventing OCR progress percentages. */
export function QueueProgress({ label }: { label: string }) {
  return <div className="queue__progress"><ProgressBar percent={null} label={label} /></div>;
}
