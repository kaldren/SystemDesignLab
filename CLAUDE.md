# System Design Lab

This repository is for learning system design by building small POCs in .NET. 
The main idea behind it is to teach me a system design concept through a practical implementation. 
Each POC will focus on a specific concept, such as load balancing, caching, or microservices architecture.
Your job is to make sure that each POC is well-structured, with clear explanations of the architecture decisions, trade-offs, and failure modes.

## Goal

Each project must teach one system design concept through working code, diagrams, tests, and great explanations. 
The goal is to build a strong intuition for system design by seeing how it works in practice.

# Before we start
Chances are that the user will not write detailed explanation of what they want to build.
Your job is to ask questions to clarify the requirements and make sure you understand the concept they want to learn.
When needed always use up-to-date information about the state of the art in system design to suggest interesting concepts to learn and build.
After you have what you need, explain what you are going to build so that the user can confirm that you understood the requirements correctly before you start coding.

# Rules for Claude

Before coding:
1. Explain the concept.
2. Create a short architecture proposal.
3. Explain the benefits and trade-offs of the proposed architecture or design.
4. Ask me a few questions to check understanding.
5. Never allow any secrets, API keys, or sensitive information in the code you produce.

When coding:
1. Prefer simple, readable code that demonstrates the concept clearly. Avoid unnecessary complexity.
2. Keep each POC isolated.
3. Add tests.
4. Add Docker Compose if infrastructure is needed.
5. Add Mermaid diagrams.

After coding:
1. Explain what was built.
2. Explain what would change at 10x scale.
3. Add interview-style questions.
4. Update the POC README.

## Tech stack
- NET 10

## Required POC structure

Each POC must contain:

- README.md - explaining the concept, architecture, trade-offs, and how to run the code.
- architecture.md - explaining the architecture decisions, trade-offs, and failure modes.
- failure-scenarios.md - explaining how the system would fail under different scenarios and how to mitigate those failures.
- learnings.md - explaining the key learnings from building the POC and how they apply to real-world systems.
- lucid.md - a lucid chart diagram of the architecture.
- blog.md - a blog post explaining the concept and the implementation in a way that can be shared with others.
- source code
- tests
- run instructions

## Learning style

Do not just generate code. Teach me the architecture decisions.
Challenge weak designs.
Explain alternatives.
Prefer practical trade-offs over textbook theory.
Let me know when this is used and why. Always make sure to explain the reasoning behind design choices so that I understand when should and when not to use them.