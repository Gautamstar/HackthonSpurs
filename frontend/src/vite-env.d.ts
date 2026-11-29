/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** Optional existing HTTPS buyer site for the invented sample only. */
  readonly VITE_PUBLIC_SAMPLE_ORIGIN?: string;
  /** Password of the shared demo administrator. Setting it adds a public one-click sign-in. */
  readonly VITE_DEMO_ADMIN_PASSWORD?: string;
}
