# Atendimento & Pedidos — revisão do núcleo web do TCC

Aplicação acadêmica para uma loja publicar produtos e um cliente registrar e acompanhar pedidos. Esta revisão conecta a interface React a uma API ASP.NET Core com persistência SQLite, autenticação real e controle de estoque.

**Origem:** TCC em equipe, código `ProjetoFinal`, referência `RumanLucas2/ProjetoFinal`, cópia de Carlos em `kahfontess/ProjetoFinal`. Não é o projeto `tcc_elPvd`. Consulte [origem e mudanças](docs/ORIGEM.md).

## O que está disponível

- Cadastro de contas de cliente e loja, login e encerramento da sessão.
- Cada loja cria, edita e retira os próprios produtos do catálogo.
- Catálogo público com filtro de loja, preço em reais, categoria e estoque.
- Carrinho de uma loja por pedido e confirmação com preço calculado pela API.
- Área do cliente com seus pedidos; área da loja com pedidos recebidos.
- Fluxo recebido → em preparo → pronto → concluído. É possível cancelar antes de ficar pronto, devolvendo as unidades ao estoque uma única vez.
- Produtos retirados deixam de aparecer no catálogo, mantendo os itens e preços dos pedidos anteriores.
- Contas, produtos e pedidos permanecem depois de reiniciar o servidor.

### Relação com o TCC original

O contexto original informado por Carlos inclui atendimento e integração de pedidos via WhatsApp Business. **O módulo do bot/WhatsApp não faz parte da cópia de código disponível.** Carlos confirmou que dispõe somente desse código. Esta revisão não recria nem simula uma conexão ativa com WhatsApp, IA ou uma plataforma externa de entregas. O que pode ser executado e verificado aqui é o núcleo web descrito acima.

O protótipo disponível tinha login com contas simuladas, senhas em armazenamento do navegador, produtos mantidos somente no estado da tela e rotas incompletas. As correções desta versão são posteriores ao trabalho acadêmico; não são apresentadas como recursos que já estavam implementados na entrega original.

## Tecnologias e organização

| Parte | Tecnologia | Responsabilidade |
| --- | --- | --- |
| Interface | React 19, React Router 7, Vite 7, CSS responsivo | Catálogo, formulários, carrinho e painéis |
| API | C#, ASP.NET Core, .NET 8 | Autenticação, permissões e regras de negócio |
| Dados | Entity Framework Core 8 + SQLite | Contas, produtos, pedidos e itens |
| Sessão | Cookie de autenticação ASP.NET Core | Sessão de 8 horas, HttpOnly e SameSite Strict |
| Senhas | PasswordHasher do ASP.NET Core Identity | Hash com salt individual; nenhuma senha em texto aberto |
| Verificação | Python 3, biblioteca padrão | Testes HTTP com servidor e banco temporários |
| Automação | GitHub Actions | Build da interface/API e testes de integração |

```text
client/                  Interface React
server/Program.cs        Rotas, autenticação, permissões e transações
server/Data.cs           Modelo persistente, contratos e validações
server/data/             Banco e chaves da instalação local (ignorado pelo Git)
tests/test_api.py        Verificação HTTP sem depender de serviços externos
docs/ORIGEM.md           Procedência, créditos e limites da revisão
run.ps1                  Execução, build e testes no Windows
```

## Executar no VS Code / Windows

Requisitos: .NET SDK **8.0.400 ou posterior da linha 8**, Node.js **24 LTS** (ou 22.12+) com npm e PowerShell. Python 3.12+ é necessário somente para os testes. O arquivo `global.json` mantém a compilação na linha do .NET 8 usada pelo projeto.

1. Abra a pasta deste repositório no VS Code.
2. Execute a tarefa **TCC: executar** pelo menu Terminal → Executar Tarefa. Também pode usar `./run.ps1` em um terminal PowerShell.
3. Abra **http://127.0.0.1:5117**. O script compila a interface e a API e inicia um único servidor local.
4. Crie uma conta do tipo **Loja** e cadastre um produto.
5. Use outro perfil/janela privada do navegador para criar uma conta de **Cliente**, escolher o produto e registrar um pedido.
6. Volte à loja, atualize os pedidos e altere o andamento. Na conta do cliente, use **Atualizar** para acompanhar.

Não existem contas administrativas ou senhas padrão. O registro aceita apenas cliente ou loja. Em vez de manter o painel administrativo fictício com números e logs de exemplo, esta versão oferece somente as funções efetivamente ligadas à API.

```powershell
./run.ps1 -Action Build
./run.ps1 -Action Test
./run.ps1 -Action Run
```

O script pode aproveitar o Node 24 já instalado no ambiente do Codex quando o Node padrão do Windows for antigo. Fora desse ambiente, instale uma versão compatível do Node. Ele não altera sua instalação global.

### Desenvolvimento em outras plataformas

```sh
cd client
npm ci
npm run build
cd ..
dotnet restore server/Atendimento.Api.csproj --locked-mode
dotnet build server/Atendimento.Api.csproj --no-restore
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-build --project server/Atendimento.Api.csproj --no-launch-profile --urls http://127.0.0.1:5117
```

Para desenvolver com atualização automática: execute a API na porta 5117 e `npm run dev` dentro de `client` em outro terminal. A interface abre na porta **5182**; o Vite encaminha `/api` à API. Não são necessários certificados de desenvolvimento nem SQL Server externo para o fluxo local.

## Dados e regras

O banco é criado vazio em `server/data/atendimento.db`. O cadastro feito pela interface grava dados nessa instalação; não publica contas em serviços externos. O banco e as chaves da sessão ficam fora do controle de versão. Não use dados reais de clientes para demonstrações públicas.

Valores monetários são inteiros em centavos; o servidor ignora qualquer total enviado pelo navegador. As quantidades devem ser inteiras de 1 a 100 por item. Um pedido contém até 30 produtos distintos, de uma única loja. Uma transação grava pedido e baixa de estoque em conjunto. O SQLite serializa alterações concorrentes; um pedido sem estoque suficiente não é confirmado nem baixa parcialmente outros itens.

As edições de produto e as mudanças de andamento exigem a versão atual do registro. Uma edição desatualizada recebe conflito em vez de sobrescrever uma mudança feita em outra sessão. O pedido guarda nome e preço de cada item no momento da compra, independentemente de mudanças posteriores no catálogo.

## API resumida

| Método e caminho | Acesso | Resultado |
| --- | --- | --- |
| `GET /api/session` | Público | Usuário atual e token antifalsificação |
| `POST /api/auth/register` | Público | Cadastro e início de sessão |
| `POST /api/auth/login` | Público | Validação da senha e sessão |
| `POST /api/auth/logout` | Sessão atual | Encerramento da sessão |
| `GET /api/products` | Público | Catálogo ativo |
| `GET/POST /api/store/products` | Loja | Listar/cadastrar produtos próprios |
| `PUT/DELETE /api/store/products/{id}` | Loja proprietária | Editar/retirar produto com controle de versão |
| `POST /api/orders` | Cliente | Registrar pedido e baixar estoque |
| `GET /api/orders` | Autenticado | Pedidos do cliente ou da loja atual |
| `PATCH /api/orders/{id}/status` | Loja proprietária | Avançar/cancelar pedido válido |
| `GET /api/health` | Público | Estado da API e ausência de integração WhatsApp |

Todas as alterações exigem o token recebido em `/api/session` no cabeçalho `X-CSRF-TOKEN`, além do cookie quando a rota é protegida. Depois de entrar ou sair, a interface renova esse token. O navegador não guarda senha, JWT ou papel de autorização em `localStorage`. A autorização é feita novamente pelo servidor em cada rota protegida. Login e cadastro têm limite de tentativas por IP.

## Verificação

Os testes usam contas fictícias e um SQLite temporário, iniciando e encerrando seu próprio processo da API. Cobrem sessão, CSRF, permissões entre lojas/clientes, cadastro inválido/duplicado, produtos, preços do servidor, estoque, pedidos simultâneos, rollback, histórico, cancelamento e reinicialização. Não usam o banco de trabalho e não enviam mensagens externas.

```sh
python tests/test_api.py
```

A interface é compilada antes do teste completo pelo script Windows e pelo workflow. A inspeção visual e os resultados efetivamente executados ficam registrados em `docs/VERIFICACAO.md`, sem confundir build com integração externa.

## Publicação e limites

Este é um **MVP acadêmico local**, com manutenção para demonstração técnica. GitHub Pages não executa ASP.NET Core nem armazena este banco; publicar apenas os arquivos da interface ali deixaria o login e os pedidos sem API. O repositório pode ser público sem afirmar que existe uma operação online do TCC.

Uma hospedagem real precisa de servidor .NET, volume persistente para banco/chaves, HTTPS, estratégia de backups e uma linha de runtime suportada no momento da implantação. Não há pagamento, cobrança, entrega real, verificação/recuperação de e-mail, administração global ou aprovação comercial de lojas nesta versão. O andamento muda manualmente no painel da loja; a tela não faz atualização em tempo real. O esquema usa `EnsureCreated` para este MVP; mudanças futuras do banco precisam de migrações e backup antes de atualizar uma instalação existente.

## Créditos e licença

Equipe acadêmica identificada no README original: **Pedro Henrique Santos de Araujo, Lucas Albrechet Lopes Ruman, Bruna Rodrigues Cardoso e Carlos Eduardo Camacho**. A revisão é mantida na conta de Carlos, preservando a origem coletiva. O histórico privado original permanece em seu repositório; esta cópia tem um histórico próprio de manutenção.

O README antigo mencionava MIT, mas não foi encontrado um arquivo de licença que confirmasse essa concessão. Esta revisão não presume nem adiciona uma licença sobre contribuições de terceiros. Dependências mantêm as próprias licenças.

Referências técnicas: [antifalsificação no ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-8.0) e [provedor SQLite do EF Core](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/8.0.34).
