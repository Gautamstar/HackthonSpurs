/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** Password of the shared demo administrator. Setting it adds a public one-click sign-in. */
  readonly VITE_DEMO_ADMIN_PASSWORD?: string;
}
