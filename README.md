# Order Processing

Sistema de gestão de pedidos com criação síncrona, processamento assíncrono via mensageria e atualização de status em tempo real.

Ao criar um pedido, a API persiste os dados e grava o evento `OrderCreated` na **mesma transação** (Outbox Pattern). Um dispatcher publica o evento no RabbitMQ e um **worker** consome a mensagem, move o pedido para `Processando` e, após 5 segundos, para `Finalizado`. O frontend acompanha tudo em tempo real por SignalR, com fallback automático para polling.

**Stack:** .NET 9 · React 18 + TypeScript (Vite) · PostgreSQL 16 · RabbitMQ 3.13 · pgAdmin · Jaeger (tracing) · Docker Compose

---

## Sumário

- [Arquitetura](#arquitetura)
- [Como subir o ambiente](#como-subir-o-ambiente)
- [Endpoints](#endpoints)
- [Regras de negócio](#regras-de-negócio)
- [Diferenciais implementados](#diferenciais-implementados)
- [Estrutura do repositório](#estrutura-do-repositório)
- [Desenvolvimento local (sem Docker)](#desenvolvimento-local-sem-docker)
- [Testes](#testes)
- [Decisões de projeto](#decisões-de-projeto)

---

## Arquitetura

![Diagrama de Arquitetura](./docs/diagram.png)

Fluxo de uma criação de pedido:

1. `POST /orders` → pedido salvo com status `Pendente` **+** linha em `outbox_messages`, numa única transação.
2. O **outbox dispatcher** lê as pendências (`SELECT ... FOR UPDATE SKIP LOCKED`) e publica no exchange `orders.events` com `MessageId`, `CorrelationId = OrderId`, `Type = OrderCreated` e `traceparent`.
3. O **worker** consome `orders.created`, registra a mensagem em `processed_messages` (idempotência), move para `Processando`, aguarda 5s e move para `Finalizado`. Cada transição grava histórico e um evento `OrderStatusChanged` no outbox.
4. A **API** consome `orders.notifications` e faz broadcast via SignalR; o frontend atualiza a linha da tabela com destaque visual e toast.

Falhas no handler resultam em `nack` sem requeue → a mensagem vai para `orders.dead-letter`.

---

## Como subir o ambiente

Pré-requisito: Docker Desktop (ou Docker Engine) com Compose v2.

```powershell
Copy-Item .env.example .env
```

```powershell
docker compose up -d --build
```

Isso sobe, em ordem e respeitando healthchecks: PostgreSQL → RabbitMQ → API (aplica as migrations) → worker → frontend, além de pgAdmin e Jaeger.

O PostgreSQL do container é publicado na porta **5433** do host (`POSTGRES_PORT`), para não conflitar com uma instalação local de PostgreSQL na 5432. Dentro da rede do Compose os serviços falam com ele por `postgres:5432`.

| Serviço                | URL                                                      | Credenciais        |
| ---------------------- | -------------------------------------------------------- | ------------------ |
| Frontend               | http://localhost:8080                                    | —                  |
| API (Swagger)          | http://localhost:5080/swagger                            | —                  |
| Health da API          | http://localhost:5080/health                             | —                  |
| Health do worker       | http://localhost:5081/health                             | —                  |
| pgAdmin                | http://localhost:5050                                    | veja o `.env`      |
| RabbitMQ Management    | http://localhost:15672                                   | veja o `.env`      |
| Jaeger (tracing)       | http://localhost:16686                                   | —                  |

Para acompanhar o processamento:

```powershell
docker compose logs -f api worker
```

Para derrubar tudo (incluindo volumes):

```powershell
docker compose down -v
```

### Variáveis de ambiente

Nenhuma credencial está no código ou no `docker-compose.yml`. Tudo vem do `.env` (não versionado), a partir do modelo em [.env.example](.env.example): senhas do PostgreSQL, do RabbitMQ e do pgAdmin, portas publicadas, ambiente do ASP.NET e o tempo de processamento do worker (`WORKER_PROCESSING_DELAY_SECONDS`).

---

## Endpoints

| Método | Rota            | Descrição                                      |
| ------ | --------------- | ---------------------------------------------- |
| POST   | `/orders`       | Cria um novo pedido (status inicial `Pendente`) |
| GET    | `/orders`       | Lista todos os pedidos (filtro opcional `?status=`) |
| GET    | `/orders/{id}`  | Detalhes do pedido + histórico de status        |
| GET    | `/health`       | API + banco + mensageria                        |
| GET    | `/health/live`  | O processo está de pé                           |
| GET    | `/health/ready` | Dependências prontas para receber tráfego       |
| WS     | `/hubs/orders`  | Hub SignalR com o evento `orderStatusChanged`   |

**Criar um pedido**

```powershell
curl -X POST http://localhost:5080/orders -H "Content-Type: application/json" -d '{\"cliente\":\"Maria Silva\",\"produto\":\"Teclado mecanico\",\"valor\":249.90}'
```

```json
{
  "id": "019369ff-0d2e-7a51-9b60-9c2f6f3a1b22",
  "cliente": "Maria Silva",
  "produto": "Teclado mecanico",
  "valor": 249.90,
  "status": "Pendente",
  "data_criacao": "2026-11-29T18:41:10.482Z",
  "atualizado_em": "2026-11-29T18:41:10.482Z"
}
```

Erros de validação voltam como `400` em formato `ValidationProblemDetails`, com as chaves em snake_case (`cliente`, `produto`, `valor`).

---

## Regras de negócio

- Atributos do pedido: `id`, `cliente`, `produto`, `valor`, `status`, `data_criacao` (mais `atualizado_em` e o histórico).
- Status: `Pendente`, `Processando`, `Finalizado`.
- **Sequência obrigatória** `Pendente → Processando → Finalizado`, garantida no agregado: `Order.TransitionTo` só aceita avançar exatamente um passo e lança `InvalidOrderStatusTransitionException` em qualquer outro caso (pular etapa, repetir ou voltar). A API traduz isso em `409 Conflict`.
- **Consumidor idempotente**, em duas camadas:
  1. `processed_messages (message_id, consumer)` com `INSERT ... ON CONFLICT DO NOTHING` — reentregas do broker são descartadas antes do handler rodar;
  2. o próprio agregado ignora transições para um status já alcançado — mesmo um evento com `MessageId` novo não reprocessa o pedido.
  Se o handler falhar, o registro de dedup é removido para que um reenvio da dead-letter possa ser processado.
- Toda mensagem leva `CorrelationId = OrderId` (em `properties.CorrelationId` e no header `x-correlation-id`) e `EventType` (em `properties.Type` e no header `x-event-type`).
- Health checks para API, banco (`DbContext`) e mensageria (conexão + topologia do RabbitMQ), expostos pela API e pelo worker e usados nos healthchecks do Compose.

---

## Diferenciais implementados

| Diferencial | Onde |
| --- | --- |
| **Outbox Pattern** (mensageria transacional) | [`OutboxWriter`](backend/src/OrderProcessing.Infrastructure/Outbox/IOutboxWriter.cs), [`OutboxDispatcher`](backend/src/OrderProcessing.Infrastructure/Outbox/OutboxDispatcher.cs) — evento gravado na transação do pedido; dispatcher com `FOR UPDATE SKIP LOCKED`, publisher confirms, contagem de tentativas e último erro |
| **Histórico de status** | tabela `order_status_history`, alimentada pelo agregado a cada transição; exibida na timeline do drawer de detalhes |
| **Tempo real com fallback** | SignalR (`/hubs/orders`) + [`useOrders`](frontend/src/hooks/useOrders.ts): cai para polling de 3s se o hub não conectar ou cair, e mantém um poll lento de segurança de 20s mesmo conectado |
| **Testes de integração com dependências reais** | [`OrderProcessing.IntegrationTests`](backend/tests/OrderProcessing.IntegrationTests) com Testcontainers: PostgreSQL e RabbitMQ reais em containers descartáveis, API e worker em processo |
| **Tracing ponta a ponta** | OpenTelemetry: contexto W3C injetado no header `traceparent` da mensagem e extraído no consumidor, então um trace cobre `HTTP → API → Postgres → RabbitMQ → worker`. Exportado por OTLP para o Jaeger |
| **Dead-letter queue** | `orders.events.dlx` / `orders.dead-letter`, configurada via `x-dead-letter-exchange` nas filas |

---

## Estrutura do repositório

```
├── docker-compose.yml          # orquestração completa, com healthchecks
├── .env.example                # modelo das variáveis de ambiente
├── infra/pgadmin/servers.json  # servidor pré-configurado no pgAdmin
├── backend/
│   ├── Dockerfile              # imagem única (build arg PROJECT) para API e worker
│   ├── src/
│   │   ├── OrderProcessing.Core/            # domínio: Order, OrderStatus, eventos, outbox
│   │   ├── OrderProcessing.Infrastructure/  # EF Core, RabbitMQ, outbox, health, telemetria
│   │   ├── OrderProcessing.Api/             # endpoints REST, SignalR, health, Swagger
│   │   └── OrderProcessing.Worker/          # consumidor do fluxo de status
│   └── tests/OrderProcessing.IntegrationTests/
└── frontend/                   # React + TypeScript (Vite), nginx em produção
```

### Modelo de dados

| Tabela | Papel |
| --- | --- |
| `orders` | pedido (id, cliente, produto, valor, status, data_criacao, atualizado_em) |
| `order_status_history` | uma linha por transição (de, para, quando, observação) |
| `outbox_messages` | eventos pendentes de publicação (payload `jsonb`, tentativas, `trace_parent`) |
| `processed_messages` | deduplicação do consumidor (`message_id` + `consumer`) |

As migrations do EF Core ficam em `backend/src/OrderProcessing.Infrastructure/Persistence/Migrations` e são **aplicadas automaticamente** na subida da API, com retry enquanto o banco inicializa (`Database__AutoMigrate=true`).

---

## Testes

```powershell
dotnet test backend/OrderProcessing.sln
```

- **Domínio** (`OrderDomainTests`, 8 testes): sequência obrigatória de status, rejeição de pulo/repetição/retrocesso e validações de criação. Rodam sem dependências externas.
- **Integração**: exigem Docker em execução — o Testcontainers sobe PostgreSQL e RabbitMQ reais e os descarta no fim.
  - `OrdersApiTests`: contrato dos três endpoints, validação e gravação no outbox.
  - `OrderLifecycleTests`: ciclo completo `Pendente → Processando → Finalizado` com histórico na ordem certa.
  - `IdempotencyTests`: reentrega do mesmo `MessageId` e evento duplicado com `MessageId` novo — nenhum dos dois altera o pedido já finalizado.
  - `HealthCheckTests`: `/health`, `/health/live`, `/health/ready` e a presença dos checks `api`, `database` e `messaging`.

Para rodar apenas os testes de domínio:

```powershell
dotnet test backend/OrderProcessing.sln --filter "FullyQualifiedName~OrderDomainTests"
```

---

## Decisões de projeto

- **Outbox em vez de publicar direto no `POST`.** Publicar dentro do handler criaria uma janela em que o pedido existe sem evento (ou vice-versa). Com o outbox, a verdade é o banco; o dispatcher é um detalhe reexecutável. API e worker rodam o dispatcher ao mesmo tempo — `FOR UPDATE SKIP LOCKED` impede publicação dupla.
- **Idempotência no banco, não só no broker.** O RabbitMQ garante *at-least-once*; a tabela `processed_messages` e a checagem de estado no agregado transformam isso em efeito *exactly-once*.
- **Status como texto no banco** (`varchar`), não `int`: migrations e consultas manuais ficam legíveis, e a ordem da sequência vive no enum, não no schema.
- **`Guid.CreateVersion7()` como chave**: ordenável no tempo, evitando fragmentação de índice típica de UUID v4.
- **Worker exposto por HTTP só para health**: permite que o Compose (e, num cenário real, um orquestrador) verifique readiness de um processo que não atende tráfego.
- **snake_case na API**: os campos exigidos (`data_criacao`) saem exatamente com esse nome, via política global de serialização em vez de atributos espalhados pelos DTOs.
