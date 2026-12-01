
using System;
using System.Collections.Generic;

namespace DotnetMemoryLeakConsoleApp
{
    public class TaskManager
    {
        private readonly Dictionary<int, TaskItem> _taskCache = new();

        public void AddTask(int id)
        {
            var task = new TaskItem(id);

            task.OnCompleted += HandleTaskCompleted;

            _taskCache[id] = task;
        }

        private void HandleTaskCompleted(object? sender, EventArgs args)
        {
            if (sender is TaskItem task)
            {
                Console.WriteLine($"Task {task.Id} completed");
            }
        }

        public void RemoveTask(int id)
        {
            if (_taskCache.Remove(id, out var task))
            {
                task.OnCompleted -= HandleTaskCompleted;
            }
        }

        public void CompleteTask(int id)
        {
            if (_taskCache.TryGetValue(id, out var task))
            {
                task.Complete();
            }
        }
    }

    public class TaskItem
    {
        public int Id { get; }

        public event EventHandler? OnCompleted;

        public TaskItem(int id)
        {
            Id = id;
        }

        public void Complete()
        {
            OnCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    class Program
    {
        static void Main(string[] args)
        {
            var manager = new TaskManager();

            for (int i = 0; i < 10000; i++)
            {
                manager.AddTask(i);

                if (i % 2 == 0)
                    manager.CompleteTask(i);

                manager.RemoveTask(i);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Console.WriteLine("Finished.");
            Console.ReadKey();
        }
    }
}
