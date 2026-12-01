# Origem e escopo da revisão

- Projeto selecionado no portfólio: **P02 — TCC**.
- Repositório confirmado por Carlos em 1 de dezembro de 2026: `https://github.com/kahfontess/ProjetoFinal`, fork de `https://github.com/RumanLucas2/ProjetoFinal`.
- Referência do código examinado: `545e042282cc35529eec9a5cadd399a58d559d37`, branch `master`.
- `tcc_elPvd` é outro projeto e foi explicitamente excluído por Carlos.
- Equipe informada no código original: Pedro Henrique Santos de Araujo, Lucas Albrechet Lopes Ruman, Bruna Rodrigues Cardoso e Carlos Eduardo Camacho.

## Antes e depois

| Área da cópia disponível | Situação encontrada | Revisão |
| --- | --- | --- |
| `src/services/api.js` | Contas de exemplo, token fictício e senhas em armazenamento local | Login no servidor, hash de senha e cookie HttpOnly |
| `App.jsx` | Permissão baseada no papel gravado pelo navegador; rota do cliente ausente | Sessão consultada na API e permissões validadas por rota no servidor |
| `Loja.jsx` | Produtos no estado do componente, perdidos ao recarregar | Catálogo persistente por loja, edição com versão e retirada sem apagar histórico |
| API de lojas | Métodos de escrita vazios e endpoints de depuração | Rotas concretas para contas, produtos e pedidos |
| Banco/compilação | SQL Server externo, configuração incompleta e dependências preview | SQLite local, configuração mínima e SDK da linha 8 |
| Pedidos/carrinho | Modelos parciais sem fluxo conectado à interface | Área do cliente, carrinho, transação de estoque e andamento manual pela loja |
| Painel administrativo | Números e atividades de exemplo | Removido da versão executável até existir uma implementação real |
| Integrações externas | Não há módulo executável de WhatsApp na cópia | Ausência registrada; nenhuma integração simulada como ativa |

A versão revisada reconstrói a ligação entre interface e API a partir do escopo presente no ProjetoFinal. Mantém React, ASP.NET Core e a direção visual de painéis escuros com ações azuis. O código original não foi sobrescrito nem o histórico privado removido. Arquivos de configuração de conexão, segredos e dados operacionais antigos não foram importados para este novo repositório.

As funções adicionadas durante a manutenção estão descritas como revisão, sem atribuí-las à entrega acadêmica original. A contribuição específica de cada integrante no TCC não foi inferida a partir da quantidade de commits.
