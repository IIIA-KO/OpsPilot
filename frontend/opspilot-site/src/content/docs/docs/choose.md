---
title: Choose how to run it
description: Three ways to use OpsPilot, what each one needs, and where to begin.
---

There are three ways. Most people take them in this order.

| Compare                      | [In your browser](/demo/)   | [On your computer](/docs/install/)                 | [On a server](/docs/production/)       |
| ---------------------------- | --------------------------- | -------------------------------------------------- | -------------------------------------- |
| **Good for**                 | Seeing what OpsPilot does   | Trying it yourself                                 | Working with your team                 |
| **Work**                     | None                        | One command and a short form                       | Several steps, with a domain and HTTPS |
| **You need**                 | Nothing                     | Docker                                             | A Linux server, Docker, a domain name  |
| **Data**                     | Six recorded investigations | A sample shop that you can break, or your own data | Your own Prometheus and Loki           |
| **Start investigations**     | No                          | Yes                                                | Yes                                    |
| **AI key or your own model** | Not needed                  | Needed for the analysis, not for the evidence      | The same                               |

**Not sure?** [Open the demo](/demo/) first. If you like it, [install it on your computer](/docs/install/): that is one command.

## What runs where

OpsPilot is a website with its own database. You start it with Docker, and people use it in a browser. It fetches metrics and logs over the network from your Prometheus and Loki. You install nothing on the systems that you want to investigate.

The analysis comes from an AI provider that you connect. OpsPilot does not include one and does not sell one.
