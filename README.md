# OrderProcessing
A simple order management system built with .NET, React and PostgreSQL, focused on asynchronous processing through message queues and background workers.



# About the Project

OrderFlow is a full-stack application designed to manage customer orders and simulate an asynchronous order processing workflow.

Whenever a new order is created, the API persists its data and publishes an event to a messaging service. A background worker consumes the message, processes the order and updates its status throughout the workflow.

The main goal is to explore asynchronous communication, message processing, idempotency and service orchestration in a distributed application.