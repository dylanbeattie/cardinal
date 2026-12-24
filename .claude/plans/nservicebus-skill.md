# A Skill for Chapter 4's NServiceBus Code

Chapter 4 starts from 0205's finished code and replaces its plumbing with NServiceBus. Particular's Azure Loan Broker
showcase sets the style. The skill, `.claude/skills/nservicebus/`, covers only what's specific to NServiceBus.
Everything else (code style, pages, tests) stays in `.claude/CLAUDE.md`.

## Approach

1. Read the whole showcase, 0205's plumbing, and the current NServiceBus documentation.
2. Separate the showcase's patterns, which we follow, from its choices for Azure, SQL Server and demos, which we don't.
3. Try everything in a scratch solution on .NET 11, with real RabbitMQ and PostgreSQL. Write down what goes wrong.
4. Write `SKILL.md` (rules and traps), with longer samples in `references/`.
5. Extract every C# sample from the skill and compile it against 0205's messages and entities.

## Not Included

Chapter 4's code and pages.
