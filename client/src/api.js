let csrfToken;
export async function session() {
  const response = await fetch('/api/session', { credentials: 'same-origin' });
  if (!response.ok) throw new Error('Não foi possível carregar a sessão. Confira se a API está em execução.');
  const data = await response.json();
  csrfToken = data.csrfToken;
  return data.user;
}
export async function api(path, options = {}) {
  const method = options.method || 'GET';
  if (method !== 'GET' && !csrfToken) await session();
  const response = await fetch(`/api${path}`, {
    credentials: 'same-origin', ...options,
    headers: { 'Content-Type': 'application/json', ...(method !== 'GET' ? { 'X-CSRF-TOKEN': csrfToken } : {}), ...options.headers },
    body: options.body === undefined ? undefined : JSON.stringify(options.body)
  });
  if (!response.ok) {
    const data = await response.json().catch(() => ({}));
    throw new Error(data.error || ({401:'Entre na sua conta para continuar.',403:'Sua conta não tem acesso a esta ação.',404:'Registro não encontrado.',429:'Muitas tentativas. Aguarde um minuto.'})[response.status] || 'Não foi possível concluir. Atualize e tente novamente.');
  }
  return response.status === 204 ? null : response.json();
}
