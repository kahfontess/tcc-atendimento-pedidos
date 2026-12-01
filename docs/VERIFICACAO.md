# Verificação da revisão

Data: 1 de dezembro de 2026.

| Checagem executada | Resultado |
| --- | --- |
| Compilação da API com .NET SDK 8.0.416 | Sucesso, sem erros nem avisos |
| Compilação React/Vite com Node 24.22.1 | Sucesso |
| Auditoria npm das dependências instaladas | Nenhuma vulnerabilidade relatada na execução |
| Testes HTTP de integração | 14 testes passaram |
| Persistência após reiniciar o processo | Verificada pelo teste HTTP com SQLite temporário |
| Duas compras concorrentes da última unidade | Uma confirmada e uma recusada por falta de estoque |
| Inspeção visual no navegador integrado do VS Code | Pendente: a conexão com o processo de prévia ficou em timeout neste ambiente |
| WhatsApp, IA, pagamento e entrega externos | Não disponíveis nesta cópia; não testados nem apresentados como ativos |
| GitHub Actions, Linux | [Build e testes passaram](https://github.com/kahfontess/tcc-atendimento-pedidos/actions/runs/46579400430) |
| Hospedagem online da aplicação | Não realizada |

Os testes usam contas e produtos fictícios, isolados do banco de trabalho. A pasta de dados de execução, suas chaves e os arquivos gerados são ignorados pelo Git. O script Windows de execução também passou pelo fluxo completo de build e testes. O workflow repetiu a verificação em Linux com resultado positivo.

Para a conferência visual local, use a tarefa **TCC: executar** no VS Code e abra `http://127.0.0.1:5117`. Faça o percurso loja → produto → cliente → pedido → mudança de andamento. O build e os testes de API não substituem essa conferência visual.
