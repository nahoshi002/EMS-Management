/// <reference types="vite/client" />

interface ImportMetaEnv {
  /** 'dev-token' (mặc định khi `vite dev`) hoặc 'oidc' (mặc định khi build triển khai) – KT-01. */
  readonly VITE_AUTH_MODE?: 'dev-token' | 'oidc';
  /** Client OIDC của web (mặc định 'ems-web', khai báo ở Auth:Oidc:Clients của API). */
  readonly VITE_OIDC_CLIENT_ID?: string;
}

interface ImportMeta {
  readonly env: ImportMetaEnv;
}
