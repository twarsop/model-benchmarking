# model-benchmarking

The purpose of this repository is to store a set of tests that can be used to compare different AI models and at least initially will also store the results of running these benchmarking tests.

To start off with these tests will also be based on actual pieces of work that I’ve done. This way I already have an idea of what the expected output for these tasks should roughly look like.

To be able to run these tests in a repeatable way, each test will have a defined plan that can be used to execute via the agents team pattern that I have already defined in (insert repo here). This is handy to use for such testing because 1) you can use the same plan over and over again, so we define toy have the same input and 2) the agents team pattern allows for the model to be easily specified via a configuration file.

## How the models get tested

In the agent team pattern there are many possible choices for changing models. For example there are: the governor, reviewer and then for each unit there is an implementer, tester and reviewer. Testing different models for each of these would lead to a large combination space of models. So to make things simpler we will adopt the following testing strategy:

- Two groups where the models can be changed. Group 1 = governor and final reviewer, group 2 = unit implementer, tester and reviewer
- Every agent in a group uses the same model
- Group 1 models must be an equal or “higher” model

## Metrics

The metrics we are interested in for the different models are:

- Did the plan succeed overall when we know that it should? (these plans are plans that have already been executed so we know whether they should succeed or not)
- How many rounds/failures are there during the execution? (If you look at the agent team pattern that’s used you will see that it’s possible for there to be multiple rounds of execution trying to fix failures up to a maximum, in this case, of 3)
- How long did the execution take? Regardless of a success or not.
- What is the estimated cost of the run?

## Repository Structure 

We will adopt the following structure for this repository:

- top level - this readme with introductory details and results summary
- /tasks - dir containing all of the tasks
  - /(task)
    - readme explaining the task, input and plan 
    - /input - the starting position for the task. This will include both the code and a /.agent-team/plans for that will contain a singular plan that defines the task 
    - /results - containing folder for all the output runs
      - /(models) - the results of executing with the models

## Running a Task and Storing the Output

To run a task:

```
create a new branch
cd into task input folder
claude --agent governor
execute plan
```

Then to store the output:

```
copy resulting input folder somewhere else
add model folder under output
copy results in
push
```

## Results

### Task 1 - scaffss port from python to c sharp


| Council/Crew Models | Status | Fix Rounds | Time | Tokens | Cost |
| ------------------- | ------ | ---------- | ---- | ------ | ---- |
| Sonnet 5.5 High/Sonnet 5.5 High | Done | 0 | 37m | 6.5M | ~$3.56 |
| Sonnet 5.6 High/Sonnet 5.6 High | Done| 0 | 1h 17m | 9.55M | ~$5.55 |
| Opus 5.5 High/Sonnet 5.5 High | Done | 3 | 32m | 10.62M | ~$6.58 |
| Opus 5.6 High/Sonnet 5.6 High | Done | 0 | 54m | 6.47M | ~$6.07 |
| Opus 5.5 High/Opus 5.5 High | Done | 2 | 1h 38m | 9.02M | ~$10.57 |
| Opus 5.6 High/Opus 5.6 High | Done | 4 | 1h 44m | 12.02M | ~$13.50 |
